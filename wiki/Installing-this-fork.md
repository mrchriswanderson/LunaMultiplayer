# Installing this fork

The fork's client is one folder, `GameData/LunaMultiplayer`: its DLLs (`LmpClient.dll` and the libraries it uses) and its data. The same folder works on a Mac, on Windows and on Linux: KSP loads it the same way everywhere. There is nothing else to install to play: no installer, no Python, no other program.

## What you need first

| What | Why | How to get it, or check it |
| --- | --- | --- |
| Kerbal Space Program 1.12 (1.12.x) | The game LMP runs in | Steam, GOG or the KSP Store; the version is shown at the bottom of the main menu |
| A server to join | Where the other players are | From its owner: its address and port, and its password if it has one. Or run your own: [About this fork](./About-this-fork#running-a-server) |
| For an AI player: KSP AI Bridge | An AI that plays on the server with you | [Installing it](https://github.com/mrchriswanderson/ksp-ai-bridge/wiki/Installing) |

## Which file to download

<!-- latest-downloads: filled in when the wiki is published, from the Releases page -->

One zip per release, `LunaMultiplayer-<version>-<build>.zip`: the client for every system. Every release, with its notes: [Releases](./Releases).

## Install it by hand, step by step

1. **Quit KSP** if it is running. LMP needs the **Harmony** library for KSP: the folder `GameData/000_Harmony` (the mod "Harmony 2" on CKAN or SpaceDock, [KSPModdingLibs/HarmonyKSP](https://github.com/KSPModdingLibs/HarmonyKSP/releases)). Our zip does not carry it; if you had upstream LMP installed you have it already. Without it LMP's window never appears.
2. **Updating?** Copy `GameData/LunaMultiplayer/Data/settings.xml` somewhere safe first: it holds your player name and your saved servers.
3. **Delete the old `GameData/LunaMultiplayer` folder**, if there is one: files of another version must not mix with the new ones.
4. **Download** the zip (above) and **unzip** it: on a Mac, double-click it; on Windows, right-click it and choose **Extract All**. You get a folder `LunaMultiplayer`.
5. **Find your KSP folder.** In Steam: right-click Kerbal Space Program, then **Manage**, then **Browse local files**. It is the folder that holds `GameData` (on a Mac, `GameData` sits beside `KSP.app`).
6. **Move the `LunaMultiplayer` folder into the game's `GameData`.** You should then have `GameData/LunaMultiplayer/Plugins/LmpClient.dll`, and not `LunaMultiplayer/LunaMultiplayer/...`.
7. **Updating?** Put your `settings.xml` from step 2 back into `GameData/LunaMultiplayer/Data/`. (A new install makes a fresh one when KSP starts.)
8. **Start KSP.** At the main menu, LMP's window title reads "Luna Multiplayer 0.30.0r4" (or the release you installed), and its status line shows the build's commit.
9. **Join a server:** add it in LMP's window with its address and port (or pick it from the server list) and connect. Upstream's [How to play with LMP](./How-to-play-with-LMP) shows the window.

## Updating

Steps 1 to 8 again with the new zip: keep `settings.xml`, delete the old folder, put the new one in. LMP is loaded once, when KSP starts.

## Removing it

Quit KSP and delete `GameData/LunaMultiplayer`.

## If something goes wrong

- **The server refuses the join and names a release:** a server of this fork can ask for a newer release (its `MinimumGameRelease`): install the newest one.
- **"Another build" warning at the join:** the game and the server are the same release but different builds. The join goes on; the warning is in LMP's window and the server's log.
- **LMP's window title has no fork release (no `r4`):** the old folder is still there, or the new one is not in `GameData` itself.
- **Anything else:** upstream's [Troubleshooting](./Troubleshooting) applies to this fork too.

## How this zip differs from upstream's

Upstream's client zip holds a `GameData` folder that you merge into the game's folder. This fork's zip holds the `LunaMultiplayer` folder itself, which goes into `GameData`. The result is the same.
