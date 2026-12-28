# Grief Log Serverside: Development Plan

> **Status:** Recording, admin queries and the map window are built. Verified with unit tests, a simulated client on a local 1.0.32 dedicated server, and the real 1.0.32 client's main menu with sample data. The owner has tested it with real players on test1, and names and trails work for a player without mods. Not yet confirmed: crossplay and the harder attribution cases in section 8. The chest log (Phase 8) is built in 0.2.0 and tested with simulated clients and sample data, not yet with real players. Incident grouping (Phase 9) is built and tested with sample data. The three views (Phase 11) are built and tested in the real client's main menu with sample data, not yet with a real server or on a Steam Deck. **Next:** player history (Phase 10), planned.
>
> **Purpose:** Let server admins see who was where, and who built or destroyed what, between two points in time.
>
> **Authority:** This is the canonical plan for GriefLogServerside. There are no related plans.
>
> **Target:** Valheim 1.0.32, network version 42, dedicated server with crossplay, BepInEx 5, Harmony, `net48`.

**Checkbox rule:** tick an item only when its evidence exists. A build or a plugin load line isn't gameplay proof.

**Labels:** *Verified in source* means read in the decompiled 1.0.32 code. It does not mean tested in game. File names, record formats, RPC names and config keys below are proposed until built.

## 0. Outcome

A base gets destroyed overnight. An admin opens the F5 console, types `grieflog 12h`, and a window opens with the full world map. It shows each player's trail, every build and every destruction. The admin finds the base, drags the timeline, and sees who was there and what happened.

Complete when:

```text
server records -> base is destroyed -> admin runs grieflog -> map shows trails and events
-> admin asks "Who was here?" at the base -> list of who was there, when, and what they built or destroyed
```

## 1. Locked decisions

- **Name:** GriefLogServerside, GUID `catos.grieflogserverside`. The admin command stays `grieflog`. The project folder is still called `MapStealer`.
- **One DLL, two roles.** On a dedicated server it records and answers queries. On a client it only adds the viewer.
- **Players install nothing.** Vanilla PC and console crossplay players are recorded the same way.
- **The server checks admin status on every query.** The client's own admin check is only for a friendlier message.
- **It tracks positions, not the player's own map.** A vanilla client never sends its explored map, so the server can't read it. The recorded trail replaces it and adds timestamps.
- **Recording starts at install.** Nothing before that can be recovered.
- **Read-only.** The mod never changes the world, pieces or players, and never punishes anyone.
- **Attribution shows its confidence.** The viewer must never present an inferred culprit as proven (section 5.3).
- **No Jotunn.** The mod needs one command, two RPCs and one window.
- **IMGUI window.** It avoids asset bundles and is enough for an admin tool.
- **Times** are stored in UTC and shown in the admin's local time.

## 2. Goals and non-goals

### Goals

- Record every player's position, even when they hide it on the map.
- Record placed and destroyed building pieces with time, place, builder and likely culprit.
- Show a chosen time range on a full map, with a timeline to scrub and play.
- Answer "who was near this spot?" with one click.
- Show who took or added which items in chests, carts, ships and graves (Phase 8).
- Show a burst of destruction as one incident (Phase 9).
- Show one player's history across all kept days (Phase 10).
- Stay light enough to run permanently.

### Explicitly out of scope

- Recovering evidence from before install.
- Showing the player's real fog-of-war map or private pins.
- Rollback or repair of destroyed bases.
- Automatic kicks, bans or Discord alerts.
- Items picked up from the ground, including what spills from a broken chest.
- Looking inside a chest without taking or adding anything.
- Crops, terrain edits, trees and rocks. Growing crops replace themselves, which would look like destruction.
- Recording on player-hosted (non-dedicated) games.
- Defending against modified clients that send false positions or sender IDs.

## 3. Admin experience

### 3.1 Command

The F5 console must be enabled in the game's settings or with the `-console` launch option.

| Command | Result |
|---|---|
| `grieflog` | Asks which view to use. Side tabs and Player lanes then load the last 6 hours, Guided asks for the time |
| `grieflog 12h` | Last 12 hours. Accepts `m`, `h` and `d` |
| `grieflog 12h 6h` | From 12 hours ago to 6 hours ago |
| `grieflog 2026-12-28T18:00 2026-12-28T22:00` | Exact range in local time |

Invalid input prints the usage line and opens nothing.

### 3.2 Window

The window first asks **"Which view do you want?"**. Buttons at the top switch views at any time. The loaded time, an open event and a picked place come along.

| View | For | Layout |
|---|---|---|
| Side tabs | Everyone, including Steam Deck | Map left, one panel with Events, Chests, Players and Place, timeline below. Clicking the map opens a menu |
| Guided | Admins new to this, including Steam Deck | When, what, who, then the matching cases one by one |
| Player lanes | PC only | Events, map and details side by side, with one lane of time per player below |

Rules for all views:

1. **Side tabs and Guided work with left click only.** Valheim on Steam Deck has no right-click. A wheel or right-click may only be a shortcut there. Text and buttons keep their full size at 1280x800.
2. Player lanes may need the wheel, right-click and hovering. It can't be chosen on a Steam Deck (`Settings.IsSteamRunningOnSteamDeck`).
3. The map shows the whole world without fog. Far out, a case with 5 or more pieces is one numbered badge. Close in, every piece is drawn.
4. Each player has a color, a trail and a named marker at the current timeline position. Builds and destruction differ in shape as well as color.
5. Every event is a sentence with its certainty, such as "Bjorn probably destroyed 62 of Astrid's pieces". Only `confirmed` leaves out "probably".
6. "Who was here?" lists everyone who came within a circle (default 60 m, adjustable), with first and last time and what they did.
7. Times can be a quick range or exact From and To values, set with buttons or typed. An invalid value can't be loaded.
8. Escape goes back one step, then closes the window. Game input is blocked while it's open.

### 3.3 Messages

| Situation | Message |
|---|---|
| Not in a world | Join a server first |
| Not an admin | You're not an admin on this server |
| Server doesn't answer in 15 seconds | No answer. Is GriefLogServerside installed on the server? |
| Client and server protocols differ | Version mismatch, with both versions |
| Nothing recorded | Nothing was recorded in this time range |
| Result was cut | Too much data. Choose a shorter range |

## 4. Architecture and ownership

### 4.1 Engine facts (verified in source)

Re-check these after each game update.

| Fact | Where |
|---|---|
| Clients send their position every 2 seconds, whether or not it's public | Client `ZNet.SendPeriodicData` calling `SendServerSyncPlayerData` |
| The server stores it in `peer.m_refPos` | `ZNet.RPC_ServerSyncedPlayerData` |
| The dedicated server build parks its **own** reference position at 1,000,000. This does not touch `peer.m_refPos` | `Game.FixedUpdate`, server build only |
| The server knows the player's name and platform ID | `peer.m_playerName`, `m_socket.GetHostName()` |
| **Unmodded clients never send `PlayerID`**, so `peer.m_playerID` is 0. The ID is in the character object | `ZDOVars.s_playerID` on the ZDO `peer.m_characterID`, set by `Player.SetPlayerID` |
| Platform ID format differs: Steam sockets give a bare number, PlayFab sockets a prefixed ID | `ZSteamSocket.GetHostName`, `ZPlayFabSocket.GetHostName` |
| New objects from a client are created inside one method | `ZDOMan.RPC_ZDOData` calling private `CreateNewZDO(ZDOID, Vector3, int)`. Data is filled in afterwards |
| Pieces store who built them | `ZDOVars.s_creator`, matching the player ID |
| Destroying an object sends `DestroyZDO` to everyone, including the server, with the sender | `ZDOMan.SendDestroyed`, `RPC_DestroyZDO` |
| The object can still be read just before removal | `ZDOMan.HandleDestroyedZDO` |
| The sender of `DestroyZDO` is the object's **owner**, not always the attacker | `ZDOMan.DestroyZDO` checks `IsOwner()` |
| Damage or hammer removal passes through the server only if another client owns the piece | `ZNetView.InvokeRPC`, `ZRoutedRpc.RouteRPC`, `WearNTear.RPC_Damage`, `RPC_Remove` |
| Late data can recreate a dead object, which the server destroys again | `RPC_ZDOData` with `m_deadZDOs` |
| Admin check | `ZNet.IsAdmin(hostName)` |
| Chests, carts, ships and graves keep their contents in one byte array, `ZDOVars.s_items` | `Container.Save`, `Inventory.Save`, `ItemData.Save` |
| Opening a container, or using stack all or take all, makes that player its owner first. Only the owner saves changes | `Container.RPC_RequestOpen`, `RPC_RequestStack`, `RPC_TakeAllResponse`, `OnContainerChanged` |
| The server still has the old contents when new data arrives, and knows the connection it came from | `ZDOMan.RPC_ZDOData` calling `ZDO.Deserialize` |
| Breaking a container sets its health to 0, then empties it, then destroys it. The emptied data can arrive first | `WearNTear.Destroy`, `Container.OnDestroyed` |
| `TextInput.IsVisible()` blocks movement, camera, menu, map and chat input, and frees the cursor | `Player.TakeInput`, `PlayerController.TakeInput`, `GameCamera.UpdateMouseCapture`, `Menu`, `Minimap`, `Chat` |
| Biome colors and heights are available as textures | `Minimap.m_mapTexture` (public), `m_heightTexture` (private) |
| The dedicated server ships the IMGUI module, so one DLL can load on both | `valheim_server_Data/Managed` |

### 4.2 Proposed files

```text
src/GriefLogServerside/
  Plugin.cs                  entry, picks server or client role
  ModConfig.cs               settings
  Logic/                     no game or Unity types, covered by tests
    LogRecord.cs             record types, parse and format (built)
    LogStore.cs              daily files, append, range read, retention (built)
    PlayerDirectory.cs       player ID -> platform ID and name (built)
    CulpritResolver.cs       attribution and confidence (built)
    QueryCodec.cs            request, reply, compression, chunks
    TrackBuilder.cs          thinning, gaps, position at a time
    NearbyFinder.cs          who was within a radius
    TimeRange.cs             command argument parsing
    Case.cs                  one event or burst, with its title and certainty
    TrailRaster.cs           draws lines and markers into a pixel buffer
  Server/
    Recorder.cs              starts and stops recording per world (built)
    PositionRecorder.cs      samples peers (built)
    PieceRecorder.cs         builds, destructions and relayed hits (built)
    Patches.cs               observe-only Harmony hooks (built)
    QueryService.cs          admin check, background read, paced replies
  Client/
    GriefLogCommand.cs       console command
    QueryClient.cs           request, reassembly, timeout
    WorldMapTexture.cs       fog-free map image
    ViewerWindow.cs          open state, view chooser, loading, playback, shared actions
    View.cs                  base of the views, shared lists
    SideTabsView.cs, GuidedView.cs, LanesView.cs
    MapView.cs, TimelineBar.cs, TimePicker.cs
    ViewerData.cs            loaded data, filters, selection
    UI.cs, Theme.cs          controls and looks
    InputBlock.cs            blocks game input while open
```

### 4.3 Boundaries

- `Server/` never references `Minimap` or IMGUI types. `Client/` never reads log files.
- The recorder observes only. Its patches never skip or change the original game method.
- An exception in a recorder is caught and logged with a rate limit. It must never break the game's network handling.

## 5. Data, lifecycle and failure handling

### 5.1 Storage

```text
BepInEx/config/GriefLogServerside/<worldUID>/
  players.tsv            playerID, platformID, name (last line per player wins)
  2026-12-28.tsv         one file per UTC day, append only
```

Tab-separated text, so an admin can still read the files without the viewer. Numbers always use invariant culture. Tabs and line breaks are removed from names.

| Type | Fields |
|---|---|
| `J` joined, `L` left | time, player ID |
| `P` position | time, player ID, x, y, z |
| `B` built | time, player ID, prefab, x, y, z |
| `D` destroyed | time, culprit ID, confidence, prefab, x, y, z, builder ID, nearby player IDs |
| `C` container | time, player ID, `moved` or the confidence if it was broken, prefab, x, y, z, builder or grave owner ID, items held before, item changes as `name:quality:change` |

Time is Unix milliseconds in UTC.

### 5.2 Position sampling

- Check each peer every `PositionInterval` seconds (default 4).
- Write when the player moved at least 2 m, or 60 seconds have passed since the last record.
- Skip peers without a player ID or a spawned character, and positions outside the world. Before spawning, a client reports 0,0,0 or its planned spawn point.
- Start a new trail segment after a leave, or a gap over 90 seconds. Also start one after a jump too fast to be travel, such as a portal. Never draw a line across these.
- Dungeon interiors keep their x and z on the map. The y value is stored so the viewer can mark them as "inside".

### 5.3 Attribution

Record only prefabs with both `Piece` and `WearNTear`, and with a non-zero creator. World-generated ruins are skipped.

| Confidence | Condition |
|---|---|
| `confirmed` | The server relayed a hit whose attacker is that player's character, or a hammer removal from that player, in the last 10 seconds |
| `likely` | No relayed hit. The `DestroyZDO` sender is within 60 m and nobody else is |
| `unclear` | Several players are nearby, or the sender is far away. All nearby players are listed |
| `server` | The server itself destroyed the piece |

- A monster, a collapse or decay can still end up as `likely`, because it happens on the nearby player's client. The tooltip says so.
- `server` rows are still recorded, but hidden in the window unless the admin turns them on. Mods that replace pieces cause hundreds. **Known gap:** if a mod makes the server own a piece, a player's hit goes straight to the server and `RouteRPC` never sees it, so that destruction is also `server`.
- "Owner removed own piece" is shown when builder and culprit match, so normal rebuilding is easy to filter out.
- Ignore objects already in `m_deadZDOs`, so late data isn't logged as a new build and destruction.

### 5.4 Writing and reading

- Game hooks only add records to a memory queue on the main thread.
- A background worker writes the queue every 2 seconds and on shutdown. A crash loses about 2 seconds.
- Reads run in the background. Game objects are only touched on the main thread.
- A damaged or half-written line is skipped and counted, never fatal.
- If writing fails (for example, a full disk), log one error, retry later and cap the queue. The server keeps running.
- Files older than `RetentionDays` are deleted at startup and at each UTC day change. Only files matching the exact date pattern in this mod's own folder may be deleted.

### 5.5 Query protocol

```text
client -> server  GriefLogServerside_Query   protocol, request ID, from, to
server -> client  GriefLogServerside_Reply   protocol, request ID, status, chunk n of m, bytes
```

- Registered on the direct peer connection (`ZRpc`), so the server gets identity from the socket, not from the message.
- Replies are compressed and split into chunks of 32 KB or less. They're sent only while the peer's send queue is low, so the admin doesn't lag.
- Trails are thinned to about 10,000 points per player per query. A shorter range gives full detail. Events are never thinned.
- Limits: one running query per admin, a maximum range, and a maximum event count with a visible "cut" flag.
- A new request cancels the old one. Disconnecting cancels everything.

### 5.6 Chest log

**Technique, proven with simulated clients:** compare `s_items` before and after `ZDO.Deserialize` while `RPC_ZDOData` runs. The difference is what changed, and the connection tells who did it.

- Count items by prefab and quality, so moving a stack inside the chest isn't an event.
- Record containers with a builder, and graves. Skip world loot chests.
- Merge one visit into one record: collect changes per container and player, and write them 10 seconds after the last change, when someone else uses it, when it's destroyed, or on shutdown. Items taken and put back cancel out.
- If health is 0 when the contents disappear, record `broken`, never theft. If a container is destroyed with contents the server still knows, record those as `broken` too.
- Stolen means: taken by someone other than the builder or the grave's owner. The viewer says "took", not "stole", because friends share chests.
- Read items with `ItemData.Load`, never `Inventory.Load`, which would create item objects on the server.
- Unreadable or older item data is skipped and counted. It's never treated as an empty chest.
- An item the server doesn't know, for example from a mod, is shown by its number.

**Known limits:** the obliterator destroys items on its owner's client, so that player is named even if someone else pulled the lever. A chest is only as private as the game makes it, so shared bases produce many normal events.

**Keeping it quiet.** A busy server has thousands of normal chest visits, so the viewer must work with that many:

- In Side tabs, chest activity gets its own **Chests** tab and never appears in the event list. Player lanes has a Chests filter.
- The tab opens on **Took from others** only. Deposits and people using their own chests are off until the admin turns them on.
- One row per player and base area (chests within 30 m), not per visit: "Bjorn took from 6 chests, 20:14 to 20:19, emptied 4". Expanding shows chests, then items.
- Rows that emptied chests come first. A chest counts as emptied when a visit removed at least 80% of its items, and at least 10 items. All these numbers are starting values.
- A player who has also put items into that chest within the loaded range is marked "also deposits here" and sorted lower. They're never hidden, because a member of the group can steal too.
- The map shows one marker per chest, not per visit. Emptied and broken chests always show. The rest show only in the Chests tab, or in Player lanes.
- A search box filters by item, player or chest.
- "Who was here" shows one chest line per player.
- Chest records have their own limit in a query, so they can never push out destruction records. If they're cut, the tab says so.

### 5.7 Incident grouping

- Done in the viewer from data it already has, so no server change.
- Building sprees are grouped the same way, because they fill most of the list. Destroying one's own pieces is a separate, uncolored group.
- An incident is one player destroying at least 5 pieces built by others, with no gap over 60 seconds and no jump over 60 m. All three are starting values.
- One row shows the player, count, start, end and the **lowest** confidence in the group, plus how many were confirmed. It never looks more certain than its parts.
- Clicking opens the group, centers the map and moves the playhead to its end. The time handles stay put, because narrowing them would hide everything else.
- `unclear` pieces have no culprit. They form their own incident, listing everyone nearby.

### 5.8 Player history (planned)

- Click a player, or search by name or platform ID, to see sessions with join and leave times, earlier names, daily totals of own and others' pieces destroyed, and items taken from others' containers.
- Covers all kept days, not only the loaded range. The server reads the files in the background and sends totals, not raw records.
- Uses the same per-query admin check, logging and one-query limit as section 5.5.
- Clicking a day or session loads that range on the map.
- Earlier names are already kept, because `players.tsv` adds a line for each change.

**Protocol:** chest records raised the protocol to 2, and history will raise it again. Server and admins must update together. The existing version mismatch message covers the rest.

## 6. Configuration, permissions and integrations

| Section | Key | Default | Side | Meaning |
|---|---|---|---|---|
| `General` | `Enabled` | `true` | Both | Turns the mod on or off |
| `Recording` | `PositionInterval` | `4` | Server | Seconds between position checks, minimum 2 |
| `Recording` | `RecordBuilds` | `true` | Server | Records placed pieces |
| `Recording` | `RecordDestruction` | `true` | Server | Records destroyed pieces |
| `Recording` | `RecordContainers` | `true` | Server | Records items taken from and added to containers |
| `Storage` | `RetentionDays` | `30` | Server | Days to keep. `0` keeps everything |
| `Query` | `MaxRangeDays` | `7` | Server | Longest range in one query |
| `Viewer` | `NearbyRadius` | `60` | Client | Starting radius for "Who was here?", in meters |

- **Permission:** the server's `adminlist.txt`. There is no separate list.
- **CatosAntiCheat:** if it runs on the server, add `catos.grieflogserverside` to `CatosAntiCheat_AdminWhitelist.txt` and mark it as a server-side plugin clients don't need. Otherwise players may be rejected for not having it.

## 7. Safety, privacy and constraints

- Non-admins get a refusal and no data. Refusals are logged with a rate limit.
- Every admin query is written to the server log with who asked and for which range, so the tool itself can't be misused unnoticed.
- Validate every incoming value: protocol, range order, range length and chunk sizes.
- Log files hold platform IDs and movement history. They stay on the server, expire by default and are never committed or uploaded.
- The README tells server owners what is recorded, and suggests mentioning activity logging in their server rules.
- Position history isn't proof on its own. The README explains the confidence levels.

## 8. Verification matrix

| Scenario | Expected result | Evidence |
|---|---|---|
| Vanilla Steam player joins and walks | Trail matches the route | |
| Crossplay console or Xbox-app player joins and walks | Same result, correct platform ID | |
| Player hides their map position | Still recorded | |
| Player uses a portal, dies, relogs | Trail splits, no line across the map | |
| Player builds 5 pieces | 5 builds, correct builder, place and time | |
| Lone player breaks another player's wall | `likely`, correct player | |
| Two players nearby, the non-owner breaks a wall | `confirmed` for the attacker, not the piece's owner | |
| Two players nearby, the piece's owner breaks a wall | `unclear`, both listed | |
| Hammer removal | Recorded with the correct player | |
| Troll destroys a wall near a player | Not shown as `confirmed` | |
| Crops grow, trees fall, ruins break | No events | |
| Non-admin with the mod runs `grieflog` | Refused, no data sent | |
| Admin joins a server without the mod | Timeout message, no errors | |
| Server restarts | Old records load, new ones append | |
| Server process is killed | At most about 2 seconds lost, file still readable | |
| 24-hour query on a busy day | Loads without disconnecting or freezing the server | |
| Window open | Character and camera don't move, cursor is free | |
| Window closed | Controls and cursor return to normal | |
| Player takes items from another player's chest | One record with the right player, items and amounts | |
| Player uses take all, stack all, or splits a stack | Correct amounts | |
| Player opens a chest, or only moves items inside it | No record | |
| Player breaks a full chest | `broken` with its contents, not theft | |
| Someone empties another player's grave | Recorded, with the grave's owner | |
| Player who destroyed 60 pieces in 8 minutes | One incident, expandable to 60 events | |
| Player renamed and rejoined | History shows both names under one ID | |

## 9. Phased checklist

### Phase 0: Setup

- [x] Template copied and renamed to GriefLogServerside, reference DLLs in `lib/`
- [x] Engine facts in section 4.1 read in the 1.0.32 code
- [ ] Create the Gale profile `GriefLogServerside` with BepInExPack
- [x] Add the extra Unity modules (IMGUI, text rendering) to the csproj and `setup-references.ps1`
- [x] Fill in the TODOs in `AGENTS.md`, including the observe-only rule
- [ ] **Verify:** an empty build loads on both the client and a dedicated server without errors

### Phase 1: Recording prototype (go/no-go)

The riskiest part: can the server see who destroyed what?

- [x] `PositionRecorder` writes to the log (simulated client)
- [x] `PieceRecorder` catches builds in `RPC_ZDOData` (simulated client)
- [x] `PieceRecorder` catches destructions with their sender in `RPC_DestroyZDO` (simulated client)
- [x] Relayed hits and hammer removals are captured in `RouteRPC` (simulated client)
- [ ] **Verify:** one vanilla client builds and destroys pieces, and the records match
- [ ] **Verify:** with two clients, the attacker is separated from the piece's owner
- [ ] **Go/no-go:** if attribution isn't reliable, correct section 5.3 before building the viewer

### Phase 2: Storage

- [x] `LogRecord`, `LogStore` and `PlayerDirectory` with background writing
- [x] Daily files, retention and world separation
- [x] `CulpritResolver` with all four confidence levels
- [x] Clean flush on server shutdown
- [x] Tests: round trip, broken lines, day change, range edges, retention only deletes its own files, every confidence level
- [ ] **Verify:** tests pass, and records survive a restart and a killed process

### Phase 3: Admin queries

- [x] `QueryCodec` with versioning, compression and chunks
- [x] `QueryService` with admin check, limits, background read and paced sending
- [x] `QueryClient` with reassembly, cancel and timeout
- [x] `grieflog` command with range parsing. It opens the window directly, so no text summary was needed
- [x] Tests: chunk order, missing chunk, oversized values, time parsing, thinning keeps the first and last point
- [ ] **Verify:** an admin gets data, a non-admin is refused, and a missing server mod gives the timeout message

### Phase 4: Map window

- [ ] `WorldMapTexture` builds a fog-free map with water and height shading, cached per world
- [ ] Window opens from the command, closes the console and blocks game input
- [ ] Pan and zoom
- [x] Trails and named player markers, with splits at portals and relogs
- [x] Build and destruction markers with tooltips
- [x] Player and event filters
- [ ] **Verify:** a marker placed at a known in-game position appears at the same spot as on the real map
- [ ] **Verify:** input returns to normal after every way of closing the window

### Phase 5: Timeline and investigation

- [x] Start handle, end handle and playhead
- [x] Play, pause and speed
- [x] Event list that centers the map
- [x] Right-click "who was here" list with a Copy report button
- [x] Exact From and To date and time fields with validation, quick ranges and Load
- [x] Tests: position between two points, gaps, radius search edges
- [ ] **Verify:** staged grief test. One person destroys a small base, and an admin who wasn't told finds out who and when using only the viewer

### Phase 6: Hardening

- [ ] Recorder errors can't break game networking
- [ ] Measure server cost and daily file size with several players, and record the numbers here
- [ ] Test a real crossplay client
- [ ] Test alongside CatosAntiCheat with the whitelist entry
- [ ] **Verify:** every row in section 8 has evidence

### Phase 7: Release

- [x] README covers install, use, confidence levels and recorded data
- [x] CHANGELOG, manifest and icon are final
- [x] `scripts/package.ps1` succeeds
- [ ] Mod is installed on the live server by the owner
- [ ] Mod is added to catosaur.xyz (see AGENTS.md)

### Phase 8: Chest log (before release)

- [x] **Go/no-go:** the server can see who changed which items, without a client mod (simulated clients, see evidence log)
- [x] `ContainerVisits` in `Logic/`: compares two item counts and merges one visit
- [x] `ContainerRecorder` and its hooks, inside `Recorder.Guard`
- [x] `C` record in `LogRecord`, with tests for round trip and damaged lines
- [x] Protocol 2 with container events
- [x] `ChestSummary` in `Logic/`: groups visits by player and area, marks emptied chests and players who also deposit
- [x] Separate query limit for chest records
- [x] Viewer: Chests tab with grouped, expandable rows, filters and search, following "Keeping it quiet" in section 5.6
- [x] One map marker per chest, shown only while the tab is open
- [x] One chest line per player in "Who was here" and Copy report
- [x] README: what is recorded, and that "took" isn't proof of theft
- [x] Tests: partial stack, quality, moved inside, taken and put back, broken, unreadable data
- [ ] **Verify:** two real clients on test1, one without mods. All container rows in section 8 pass
- [ ] **Verify:** a crossplay client's chest use is recorded
- [ ] **Verify:** with 10,000 made-up normal visits and one staged theft, the theft is on the first screen of the tab, and the window stays smooth

### Phase 9: Incident grouping

- [x] `IncidentBuilder` in `Logic/`, with tests for gaps, distance, mixed confidence and own pieces
- [x] Grouped rows in the event list. The switch back to a plain list was removed in Phase 11, because opening a row shows every piece
- [x] Click opens the group, centers the map and moves the playhead
- [x] Copy report lists incidents before single events
- [ ] **Verify:** a staged raid shows as one incident with the right times

### Phase 10: Player history

- [ ] `PlayerHistory` in `Logic/`: sessions, daily totals and earlier names, with tests
- [ ] Server query with admin check, background read and limits
- [ ] Viewer panel with search, sessions and Copy report
- [ ] Clicking a day or session loads it
- [ ] Measure the time to read 30 busy days, and record it here
- [ ] **Verify:** totals match the log files for a real player, and a non-admin is refused

### Phase 11: Three views

- [x] `grieflog` asks for a view, and views can be switched without losing the time, event or place
- [x] Side tabs and Guided work with left click only (simulated clicks, sample data)
- [x] Player lanes with lane zoom, right-click and keyboard control (sample data)
- [x] Player lanes can't be chosen when the game reports a Steam Deck (simulated with its environment variable)
- [ ] **Verify:** an admin on a real Steam Deck finds a staged raid with left clicks only
- [ ] **Verify:** all three views with real data from a server
- [ ] **Verify:** Copy report button, and typing in the time and search fields

### Evidence log

- **2026-12-28, unit tests:** 11 of 11 pass, run under a comma-decimal culture.
- **2026-12-28, isolated local dedicated server, BepInEx 5.4.23.3:** a throwaway plugin fed fake client messages into the real game methods. Lone attacker gave `likely`. Two players nearby gave `unclear`. A relayed hit and a relayed hammer removal gave `confirmed` for the attacker, not the piece's owner. A relayed monster hit gave `unclear`. Server removal gave `server`. Late data for a dead object, a piece without a creator, a tree and a carrot gave no records. This isn't proof of behavior with real clients.
- **2026-12-28, query test on the same kind of server:** an admin got tracks, names and 12 events. A non-admin was refused with no data. Damaged queries were ignored without dropping the connection. A simulated walker's position, join and leave were recorded.
- **2026-12-28, real client, main menu, sample data:** 14 of 15 control checks passed with real window messages: pan, right-click report, Escape, event click, map click, timeline, start handle, filters, quick range, play, load. Mouse-wheel zoom could not be tested, because the wheel message never reached the game. Checked by screenshot at 1920x1080 and 1280x720.
- **Unit tests:** 24 of 24 pass.
- **2026-12-28, first real test on test1:** the admin's trail and builds were correct. The second player (no mods) had builds but no name or trail, because recording relied on `peer.m_playerID`, which only Server_devcommands sends. Fixed with `PeerIdentity`, which reads the character object.
- **2026-12-28, test1 records:** real destruction is recorded, including `likely` for a wall broken by another player. The window missed it because To stayed at the opening time. To now follows the clock until the admin sets it.
- **2026-12-28, owner's retest on test1:** a second real player without mods now shows correctly. Platform not recorded, so this isn't crossplay proof.
- **2026-12-28, chest probe on an isolated local 1.0.32 server:** 25 of 25 checks passed. A throwaway plugin used real chest, cart, Karve and grave objects and the game's own saving, and sent the data through `RPC_ZDOData` as two players. Adding, taking part of a stack, taking everything and item quality were correct and named the right player. Handing over, opening and moving items inside gave no event. Broken containers were told apart by their health. A full black metal chest is 486 bytes and takes about 0.03 ms to read. The clients were simulated, so real clients still need Phase 8's checks.
- **2026-12-28, chest log 0.2.0 on an isolated local server:** the real mod wrote the right records for all chest cases in section 5.6, including graves, broken chests, a world chest and damaged contents. The older attribution, query and tracking checks still gave the same results. Clients were simulated.
- **2026-12-28, Chests tab in the real client, main menu, sample data:** 8 of 8 click checks passed, including typing a search. 10,000 normal visits became 9 rows, with the staged theft above them. An open tab runs at the full 60 frames per second. Dragging a time handle takes about 91 ms per frame, of which 87 ms is redrawing five long trails and was there before. Checked by screenshot at 1920x1080 and 1280x720.
- **2026-12-28, owner's test on test1:** a real player putting 118 items into their own chest and taking them out was recorded with the right items and amounts. Taking from someone else's chest is not yet tested with real players.
- **2026-12-28, incident grouping in the real client, main menu, sample data:** 230 events became 10 rows. Opening, closing, picking an event on the map and turning Group off all worked, 6 of 6 click checks.
- **2026-12-28, crossplay server:** test1 runs with `-crossplay`, so the owner's tests there prove recording and queries on a crossplay server. Both recorded players have Steam IDs, so a console or Xbox-app player is still untested.
- **2026-12-28, release decision:** the owner chose to release 1.0.0 without the staged two-player raid, chest theft and non-admin tests. Those items stay unticked.
- **Unit tests:** 36 of 36 pass.

- **2026-12-29, three views in the real 1.0.32 client, main menu, sample data:** a throwaway plugin sent real left and right click, drag and key messages. Chooser, map menu, all four tabs, scroll arrows, zoom buttons, all Guided questions, lanes, place check, Escape and view switching gave the expected state. The simulated wheel message still doesn't reach the game, so wheel input was injected into the window code instead. Checked by screenshot at 1280x720, 1280x800 and 1920x1080, with no exceptions. Loading and answers from a server were not part of this test.
- **2026-12-29, 10,000 extra scattered builds:** Side tabs and Player lanes stay at 60 frames per second, and about 38 to 45 while playing.
- **2026-12-29, live server with ServersideQoL (read-only check):** 557 of 734 destroyed pieces were `server`. 436 of them were removed within 10 seconds of being built at the same spot, and 95 in one second. This fits a mod replacing pieces. Real destruction was still recorded as `likely` (169) and `unclear` (8). The toggle that hides them is covered by a unit test for the report, but not yet checked in the game.
- **Unit tests:** all pass, including new ones for cases, chest cases and time inside a circle.

## 10. Open tuning points

- **Trail drawing:** redrawing five full trails takes about 87 ms at 1920x1080, so dragging and playback look choppy when zoomed out. Speed up `TrailRaster` if admins notice it.

- **Sampling and retention:** 4 seconds and 30 days are starting values. Adjust after the Phase 6 measurements.
- **Later versions:** Discord alerts, item pickup, crops and terrain edits, report export.
