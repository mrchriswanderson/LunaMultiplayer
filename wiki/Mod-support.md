Most mods, including part mods, (mods that add new parts) visual mods (mods that improve the visuals of KSP) and planet packs (mods that add new planets/moons/stars/more exotic stuff) should work completely fine with LMP.
Some other mods, like MechJeb and Kerbal Engineer also work, but anything complex tends to break.

To control what parts/mods clients are allowed to use, server owners can use the [LMPModControl](./Mod-file) config file.
If mod control is turned off, some clients might not have the same mods as other clients. Players will not be able to see vessels that use parts they don't have. This also goes for DLC parts, not just modded ones.

This is a list of the mods that are known not to work:
#### BDArmory:
The BDA mod, as well as BDAc and BDA+ do not work, but there is a fork of BDAc called [BDAMP](https://github.com/jrodrigv/BDAMultiplayer/releases) which syncs weapons between players.
#### USI/Other life support mods
Life support mods, like USI, won't work without an additional plugin, as there are a lot of things to sync between players. No one seems to have made that plugin yet.
#### Kerbal Konstructs
Kerbal Konstructs works, but statics aren't synced in real-time, so some mods that depend on it (such as Kerbal Colonies) won't work very well in multiplayer. You can use the [LunaCompat](https://github.com/TheXankriegor/LunaCompat) plugin to synchronise them.
#### Procedural Parts
Procedural Parts seems to cause disconnection issues when using it with LMP, as [some players](https://forum.kerbalspaceprogram.com/index.php?/topic/168271-143-luna-multiplayer-lmp-beta/&do=findComment&comment=3386736) report.
#### KSP Recall
KSP Recall adds a lot of hidden resources to vessels, bloating the sizes of vessels and causing vessel synchronisation to fail.
#### VesselMover
There are a lot of reports about VesselMover not working when used with LMP.
#### KSP1 Retooled
Retooled changes the version reported by the game from 1.12.5 to 1.13.0 and doesn't provide certain necessary function calls and is thus fully incompatible with LMP. At least for now, we have no plans to support this new version or other similar "mods" that break existing functionality, especially while things are still subject to change over there.

For more information, see the [Mod testing page](./Mod-testing) and [List of working mods](./Supported-mods)