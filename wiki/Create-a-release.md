### List of things to check before doing a release
- `appveyor.yml` Must have the correct LMP version
- `LunaMultiplayer.version` Should have the corret KSP and LMP version
- All `AssemblyInfo.cs` files should contain the correct LMP version number
- `KSPCompatible.cs` must contain the correct KSP version
- `ModControlStructure.cs` must list all common part and resources
- `Postman_Release.txt` should have the release information correctly