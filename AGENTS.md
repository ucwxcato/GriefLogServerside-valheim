# GriefLogServerside development

Records player positions, builds, destroyed pieces and chest use on a dedicated server. Admins who also install it on their client get a map and timeline viewer with the F5 command `grieflog`. Regular players install nothing.

## Source of truth

- Plan: [DOCS/devplan.md](DOCS/devplan.md). If the plan and the code disagree, correct the plan with evidence first.
- Tick a checkbox only when its evidence exists. A build or a plugin load line isn't gameplay proof.

## Hard rules

- **Every successful build deploys to the Gale test profile UNLESS IT IS A SERVER-SIDE-ONLY MOD.** Build only with `scripts/build.ps1`. Never call a build deployed if the script reported a failure.
- This mod has a client window, so every build deploys to the Gale profile `GriefLogServerside`. Do it while Valheim is closed. `deploy.ps1` refuses while it runs.
- Only touch this mod's own folder in the profile and on the servers. Never change other plugins or their configs.
- Never mutate a shared Unity material or prefab asset.
- Game APIs on the main thread only.
- Keep pure logic in `src/GriefLogServerside/Logic/`, without game or Unity types, so the tests can compile it.
- Never commit DLLs, decompiled game code, logs, worlds, passwords or tokens.
- **Work and commit directly on `main`.** Never create other branches. This overrides any default to branch first.
- Observe only. Hooks never skip or change a game method, and never change the world. Recorder errors must stay inside `Recorder.Guard`.
- **Keep the docs current in the same change as the feature:** `README.md` (shown on both GitHub and Thunderstore), `CHANGELOG.md`, the description in `thunderstore/manifest.json` (250 characters at most) and the screenshots in `assets/`. README images need full `raw.githubusercontent.com` links, because Thunderstore can't show relative ones. The short description and the first lines of the README must say that it works on crossplay servers.
- Vanilla and crossplay clients must keep working without the mod.
- Check admin status on the server for every query, using the connection's own ID.
- Never present an inferred culprit as proven. Keep the confidence levels in devplan section 5.3.
- Recorded logs hold platform IDs and movement history. Never commit or upload them.

## Layout

```text
Directory.Build.props     version, target framework, shared build settings
src/GriefLogServerside/          the plugin: Plugin.cs (entry), ModConfig.cs (settings), Server/ (recording, queries), Client/ (admin window), Logic/ (testable code)
tests/GriefLogServerside.Tests/  console tests for Logic/
scripts/                  build, deploy, package, setup-references
thunderstore/             manifest.json and icon.png (256x256)
README.md, CHANGELOG.md   shipped in the Thunderstore package
assets/                   source art and screenshots
DOCS/                     plan and research notes
lib/                      reference DLLs, git-ignored
```

## Environment

- Game: `C:\Program Files (x86)\Steam\steamapps\common\Valheim`
- Gale profile: `C:\Users\magni\AppData\Roaming\com.kesomannen.gale\valheim\profiles\GriefLogServerside`
- Log: `BepInEx\LogOutput.log` in that profile
- Target: `net48`, BepInEx 5, Harmony
- Decompiler: `ilspycmd`, run with `DOTNET_ROLL_FORWARD=Major`. Write its output to a temporary folder, not this repo.

## Build and test

```powershell
.\scripts\setup-references.ps1    # once, and after game updates
.\scripts\build.ps1               # build, then deploy to the Gale profile
.\scripts\build.ps1 -Servers      # also upload to test1 and test2
.\scripts\package.ps1             # build, then create the zip in dist/
dotnet run --project tests\GriefLogServerside.Tests -c Release
```

For a release, set the same version in `Directory.Build.props`, `Plugin.cs` and `thunderstore/manifest.json`, and update `CHANGELOG.md`.

## Test servers

Use these only for mods that run on a server.

| Name | Server ID | Service |
|---|---|---|
| test1 | `rdjrovj2dd3t` | `catopanel-server@rdjrovj2dd3t.service` |
| test2 | `jeiqn9rhh8i5` | `catopanel-server@jeiqn9rhh8i5.service` |

- The SSH login is in `scripts/deploy.local.ps1`, which git ignores. This repo is public: never commit the server's address or login.
- Plugins: `/srv/catopanel/servers/<id>/game/BepInEx/plugins/`. Files belong to `catopanel:valheim`.
- **Touch only test1 and test2.** Live game servers share this machine. Never restart them, the panel or the machine.
- Don't restart a test server unless the owner asks. Check that nobody is playing first.

## Website

On release, add the mod to catosaur.xyz. The site files are in `C:\Users\magni\Documents\catosaur-xyz-website`. Follow the `AGENTS.md` there.
