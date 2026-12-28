# Grief Log Serverside

**Find out who griefed your server. Works on crossplay servers, and players install nothing.**

The mod records where players go, what they build, which pieces get destroyed and what they take from chests. Admins open a window with a map and a timeline to see what happened.

![Side tabs: player trails on the map, a list of events and a timeline](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-overview.png)

*The screenshots use made-up players and events.*

## Install

Regular players install nothing, whether they play on Steam or through crossplay. Only the server and the admins need the mod.

1. **Server:** put `GriefLogServerside.dll` in `BepInEx/plugins/GriefLogServerside/` on the dedicated server and restart it.
2. **Admins:** install the same version of the mod on your own game with Gale or another Thunderstore mod manager. You must be in the server's `adminlist.txt`.

Recording starts when the mod is installed. It can't show anything from before that.

## Use

Press F5 and type `grieflog`. The console must be enabled in the game's settings, or with the `-console` launch option.

| Command | Opens |
|---|---|
| `grieflog` | The window. Side tabs and Player lanes start with the last 6 hours, Guided asks you for the time |
| `grieflog 12h` | The last 12 hours. Also takes minutes (`30m`) and days (`2d`) |
| `grieflog 12h 6h` | From 12 hours ago to 6 hours ago |
| `grieflog 2026-12-28T18:00 2026-12-28T22:00` | An exact range |

First you choose a view. You can switch at any time with the buttons at the top, and the event or place you have open comes along.

![The question "Which view do you want?" with Side tabs, Guided and Player lanes](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-chooser.png)

| View | Good for | Controls |
|---|---|---|
| **Side tabs** | Looking around on the map with a list next to it | Left click only. Made to work on Steam Deck |
| **Guided** | Admins who are new to this. It asks what happened, when and to whom, then shows the matching cases one by one | Left click only. Made to work on Steam Deck |
| **Player lanes** | Seeing everything on one screen, with a timeline for each player | PC only. Uses the scroll wheel, right-click and hovering |

### Side tabs and Guided

- Drag to move the map. Use **+**, **-** and **All** to zoom, or a scroll wheel if you have one.
- A number on the map is one event with that many pieces or chests. Red ones are worth a look first.
- In Side tabs, click the map for a menu: open the event, zoom in, or ask **Who was here?** The answer shows who was there, when, and what they did. **-** and **+** change the size of the circle, and **Copy report** puts it on your clipboard as text.
- Press **Play** to watch what happened, or drag the timeline. The white handles narrow the time range.
- Click the time at the top left to choose another one. Times are your own local time.
- A burst of building or destruction by one player is one row, such as "Bjorn probably destroyed 62 of Astrid's pieces". Click it to see every piece. Its confidence is the lowest one in the group.
- Untick **Rebuilding** to hide players destroying their own pieces.
- Tick **Server** to see pieces the server removed by itself. They are hidden at first.

![Who was here: the players near a destroyed building, with what each one built and destroyed](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-who-was-here.png)

![Guided: one case with its pieces, the certainty and the map](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-guided.png)

### Player lanes

- Scroll on the lanes to zoom in on a moment. Hold Shift and scroll to move in time.
- Click a block to open that event, or anywhere else to move to that time.
- **Right-click the map** to see who was there. The lanes light up for the time each player was inside the circle.
- Space plays and pauses. The left and right arrow keys go to the previous and next event.

![Player lanes: events, map and details above one lane of time per player](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-lanes.png)

## How sure is it?

The game doesn't always tell the server who broke a piece, so every destroyed piece has a confidence level.

| Level | Meaning |
|---|---|
| Confirmed | The server saw this player hit or remove the piece just before it was destroyed |
| Likely | This was the only player nearby. A monster or a collapse is still possible |
| Unclear | The server can't tell. Everyone nearby is listed |
| Server | The server itself removed the piece. Hidden unless you turn it on |

Look at the whole picture before you ban someone. One "likely" wall can be a troll. Sixty in a row while the owner is offline is something else.

Server removals usually come from another mod. ServersideQoL, for example, replaces pieces right after they are built. If you use a mod that lets the server simulate buildings, turn them on when you investigate, because pieces broken by players may be listed there too.

Crops, trees, terrain and items picked up from the ground are not recorded.

## Chests

The **Chests** tab in Side tabs shows who took items from chests, carts, ships and graves that belong to someone else. Each row is one player in one base. Click it to see the chests, then a chest to see the items.

- **Emptied** means one visit took at least 80% of the items, and at least 10. These rows come first.
- **Broke** means the chest was destroyed with items inside. The confidence levels above apply.
- **Also stores items here** means the player stores items in the same chests, so they probably share them.
- Tick **Deposits** or **Own chests** to see normal use too, or search for an item, player or chest.

![The Chests tab, with a player who emptied two chests at the top](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-chests.png)

Taking something isn't proof of theft, because friends share chests. Someone who only looks inside a chest is not recorded. Guided shows the same events under **Items are missing**, and Player lanes shows them as white blocks.

## What is stored

The server keeps player names, platform IDs, positions, builds, destroyed pieces and chest changes in `BepInEx/config/GriefLogServerside/`. Records are deleted after 30 days by default. Every time an admin loads the log, it's noted in the server's log file. Consider telling your players that the server records activity.

## Settings

The config file is `BepInEx/config/catos.grieflogserverside.cfg`. It appears after the first start. Restart after changing a setting.

| Setting | Default | Used by | What it does |
|---|---|---|---|
| `General` / `Enabled` | `true` | Both | Turns the mod on or off |
| `Recording` / `PositionInterval` | `4` | Server | Seconds between position checks. Minimum 2 |
| `Recording` / `RecordBuilds` | `true` | Server | Records placed pieces |
| `Recording` / `RecordDestruction` | `true` | Server | Records destroyed pieces |
| `Recording` / `RecordContainers` | `true` | Server | Records items taken from and added to chests, carts, ships and graves |
| `Storage` / `RetentionDays` | `30` | Server | Days to keep records. `0` keeps everything |
| `Query` / `MaxRangeDays` | `7` | Server | Longest time range an admin can load at once |
| `Viewer` / `NearbyRadius` | `60` | Admin | Starting size of the "Who was here?" circle, in meters. You can change it in the window too |
