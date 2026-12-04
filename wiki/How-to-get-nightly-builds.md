Every time a developer pushes some code to this repo a new build is triggered in [AppVeyor](https://ci.appveyor.com/project/gavazquez/lunamultiplayer/branch/master).
This build is more updated than the latest [stable release](./How-to-get-the-latest-version-of-LMP) but it might contain new bugs.

This manual describes how to **manually** get a build from AppVeyor or GitHub, alternatively, you can use the automatic updater on [this repo](../../../../LunaMultiplayer/LunaMultiplayerUpdater) or use the `nightly-builds` channel on [our discord](https://discord.com/invite/wKVMhWQ)

There are two locations where you can download the nightly builds from:


### GitHub Releases (WIP)

1) Go to https://github.com/LunaMultiplayer/LunaMultiplayer/releases
2) The topmost entry has a "Pre-release" label next to it
3) Go to the "Assets" section of this entry
4) Download `LunaMultiplayer-Client-Debug.zip` or `LunaMultiplayer-Client-Release.zip`. The second one might be slightly more performant, the first one has more debug information in its log output to help fix potential bugs.


### AppVeyor

1) Go to [this website](https://ci.appveyor.com/project/gavazquez/lunamultiplayer/branch/master) and follow this steps:

2) Check that the latest build is GREEN. This means that the code compiles correctly. Otherwise, press the "History" link and select the latest GREEN build.

3) Now select the configuration you prefer.
- DEBUG builds include more detailed information  about what's running on LMP and should be the preferred selection.
- RELEASE builds have more simple UI and are intended for final releases to the public and non beta testers

![Step1](../blob/master/Documentation/Betatesters/1.png?raw=true)

4) Once you've selected the configuration, press the "ARTIFACTS" button

![Step2](../blob/master/Documentation/Betatesters/2.png?raw=true)

5) Now download the .zip file that contains the latest build. 

![Step3](../blob/master/Documentation/Betatesters/3.png?raw=true)

6) Once you've downloaded the file, follow the [installation manual](./How-to-install-LMP) to put the files where they belong

7) If you find a bug while testing, please be sure to report them trough the [issues](../issues) page