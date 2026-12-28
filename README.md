# Grief Log Serverside

**Find out who griefed your server. Works on crossplay servers, and players install nothing.**

The mod records where players go, what they build, which pieces get destroyed and what they take from chests. Admins open a window with a map and a timeline to see what happened.

![The Grief Log window with player trails on the map, a list of events and a timeline](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-overview.png)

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
| `grieflog` | The window, ready for you to enter dates and times |
| `grieflog 12h` | The last 12 hours. Also takes minutes (`30m`) and days (`2d`) |
| `grieflog 12h 6h` | From 12 hours ago to 6 hours ago |
| `grieflog 2026-12-28T18:00 2026-12-28T22:00` | An exact range |

In the window:

- Enter From and To, then press **Load**. Times are your own local time.
- While **Now** is on, To follows the clock. Press Load again to fetch the latest events. Typing an end time turns it off.
- Scroll to zoom and drag to move the map.
- **Right-click a spot** to see who was there, when, and what they did. **Copy report** puts it on your clipboard as text.
- Drag the timeline or press **Play** to watch what happened. The white handles narrow the time range.
- Click an event to jump to that place and moment.
- A burst of building or destruction by one player is one row, such as "Destroyed 62 of Astrid's pieces". Click it to see every piece. Its confidence is the lowest one in the group. Untick **Group** for the plain list.

![Who was here: the players near a destroyed building, with what each one built and destroyed](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-who-was-here.png)

## How sure is it?

The game doesn't always tell the server who broke a piece, so every destroyed piece has a confidence level.

| Level | Meaning |
|---|---|
| Confirmed | The server saw this player hit or remove the piece just before it was destroyed |
| Likely | This was the only player nearby. A monster or a collapse is still possible |
| Unclear | The server can't tell. Everyone nearby is listed |
| Server | The server itself removed the piece |

Look at the whole picture before you ban someone. One "likely" wall can be a troll. Sixty in a row while the owner is offline is something else.

Crops, trees, terrain and items picked up from the ground are not recorded.

## Chests

The **Chests** tab shows who took items from chests, carts, ships and graves that belong to someone else. Each row is one player in one base. Click it to see the chests, then a chest to see the items.

- **Emptied** means one visit took at least 80% of the items, and at least 10. These rows come first.
- **Broke** means the chest was destroyed with items inside. The confidence levels above apply.
- **Also deposits here** means the player stores items in the same chests, so they probably share them.
- Tick **Deposits** or **Own chests** to see normal use too, or search for an item, player or chest.

![The Chests tab, with a player who emptied two chests at the top](https://raw.githubusercontent.com/ucwxcato/GriefLogServerside-valheim/main/assets/window-chests.png)

Taking something isn't proof of theft, because friends share chests. Someone who only looks inside a chest is not recorded.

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
| `Viewer` / `NearbyRadius` | `60` | Admin | Size of the right-click search, in meters |
