### Remember to ALWAYS ATTACH THE LOG files whenever submitting a bug and follow the bug template of the github issues.
### Bugs without logs will be ignored and automatically closed!

In order to help developers to find the error faster, it's important that you run KSP with the DEBUG player. In order to do it follow this manual:

1) Download the KSP_x64_Dbg.exe from [here](https://github.com/LunaMultiplayer/LunaMultiplayer/blob/master/External/DebugLMP/KSP_x64_Dbg.exe) and paste it to your KSP directory (example: D:\Steam\SteamApps\common\Kerbal Space Program\)

2) Open a command prompt in that directory (shift right clic in the empty space of the explorer and select "open command window here". In it enter the command "mklink /J KSP_x64_Dbg_Data KSP_x64_Data". 
   You will now have a KSP_x64_Dbg_Data folder that points to the stock KSP_x64_Data.

3) Put the PlayerConnectionConfigFile from [here](https://github.com/LunaMultiplayer/LunaMultiplayer/blob/master/External/DebugLMP/PlayerConnectionConfigFile) in the KSP_x64_Data directory (it makes the mono debugger starts its listening port)

4) Launch KSP with the KSP_x64_Dbg.exe