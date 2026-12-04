## Building LMP
If you're developing LMP or just wanting to test an in-development branch, then you'll need to test the version of the code on your device. In order to do that, you'll need to actually create the mod from the code.  
The process to do just that, called "building the mod", is actually quite simple.  
Assuming that you've already gotten the source code you want to build on your machine, you'll only need two more things, the first of which being the .NET SDK.

You'll need the .NET 10 version for virtually all development on LMP nowadays. You can get it [here](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Make sure to get the SDK from the left side of the page rather than the runtime from the right side. The runtime contains all the tools LMP itself needs in order to run, but it doesn't have all of the tools required to make new versions.  
Don't worry about installing the .NET 10 runtime for running the LMP server if you haven't already done so. The runtime comes packaged with the .NET 10 SDK, so you don't need another copy of the runtime just to run the server. You also don't have to uninstall the .NET 10 runtime if you already have it installed.

Next, we need some of KSP's binaries so that the .NET SDK knows what libraries we're using. You can find them all in your KSP directory under `KSP_x64_Data/Managed`. Here's the list of `dll` files we need: `Assembly-CSharp.dll`, `UnityEngine.dll`, `UnityEngine.AnimationModule.dll`, `UnityEngine.CoreModule.dll`, `UnityEngine.ImageConversionModule.dll`, `UnityEngine.IMGUIModule.dll`, `UnityEngine.InputLegacyModule.dll`, `UnityEngine.PhysicsModule.dll`, `UnityEngine.TextRenderingModule.dll`, `UnityEngine.UI.dll` and `UnityEngine.UnityWebRequestModule.dll`. Put them all in the `External` folder under `KSPLibraries`. You luckily only need to do this once.

Now we can actually build LMP. Start by running the `build-lmp-projects.bat` script. You can find it in the Scripts folder.  
This script will take a few seconds to run. Once it's complete, you will have technically finished building the mod, though the client isn't ready to be put into your `GameData` folder just yet. You've only generated the `GameData/LunaMultiplayer/Plugins` folder and Harmony, without any of the other stuff like localisations and icons.

Next, you'll need to edit the `SetDirectories.bat` script, which is also in the Scripts folder.  
On line 5, you'll see something beginning with `SET KSPPATH=`. Replace whatever comes after it with the path to your KSP directory, for instance `C:\Program Files (x86)/Steam/common/Kerbal Space Program`. If you're planning on running multiple clients, then you can change line 7 to `SET KSPPATH2=` followed by the path to another KSP directory. It'll put the fully finished client into both directories' `GameData` folder that way.

Finally, the last step is to run the `CopyToKSPDirectory.bat` script. It is, again, in the Scripts folder.  
The previous step was important because this script runs the `SetDirectories.bat` script. Running this script should put the `LunaMultiplayer` folder in your KSP directory, alongside a copy of Harmony. If you changed line 7 in the previous script, it should do this for both directories.

You'll find the builds for the server and master server in `Server/bin/Debug/net10.0` and `LMPMasterServer/bin/Debug/net10.0` respectively.

## Tips & Troubleshooting
Nothing here right now. Nothing that's directly related to the building process, that is. There's still some troubleshooting and tips on other pages.