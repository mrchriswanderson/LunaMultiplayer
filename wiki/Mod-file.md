Whenever you start a server, if a mod control file doesn't exist a default file `LMPModControl.xml` will be created in the `Config` folder in your server directory.

Whenever a client connects to a server it receives the mod file info, if the setting **ModControl** is ON (`true` in `GeneralSettings.xml`) on the server side, LMP will prevent players from launching a vessel which contains parts that are not explicitly allowed.  
You can turn **ModControl** off (`false`) but then players will not see the vessels that have parts that they don't have, you _have_ to make sure that all players have the exact same set of mods installed in this case. This is not recommended.

**The easiest way to create a mod file for your set of mods is trough the LMP settings menu inside KSP** and then clicking on the `Generate a server LMPModControl.xml` button. This generates an `LMPModControl.xml` inside the root of your KSP instance, copy this file over into the `LMPServer/Config` folder.


### Mod control file sections

------------------------------------------------------------------------------------------

This setting allows to load .dlls that are NOT listed on the `MandatoryPlugins` list and that are NOT in the `ForbiddenPlugins`

```XML
<AllowNonListedPlugins>true</AllowNonListedPlugins>
```

Turning this to false disable mods except the ones that are mandatory

------------------------------------------------------------------------------------------

This section allows to specify required expansions

```XML
  <RequiredExpansions>
    <string>MakingHistory</string>
    <string>Serenity</string><!-- Serenity = Breaking Ground -->
  </RequiredExpansions>
```
------------------------------------------------------------------------------------------

In this section you can specify mandatory plugins that every client must have. 
You can also specify:
- The SHA256 hash of the file if you want to force the clients to have a specific version but that is optional.  
To generate this hash you can go to [https://md5file.com/calculator](https://md5file.com/calculator) or generate a mod file within KSP in the LMP-options screen
- A link to download the described mod
- Some comment to display to users who don't have this mod

Example:
```XML
<MandatoryPlugins>
  <MandatoryDllFile>
    <Text>Version: 1.4.7.2 You need this mod because in our server we love it!</Text>
    <FilePath>gcmonitor/KSPUIHelper.dll</FilePath>
    <Sha>18-26-C5-88-E7-EB-E8-DC-A2-1C-F2-BD-B7-73-24-9B-CF-D9-9F-E1-03-91-D2-04-B6-EC-9E-44-BD-9B-46-99</Sha>
    <Link>http://www.curse.com/supermodforKSP/download</Link>
  </MandatoryDllFile>
  <MandatoryDllFile>
    <FilePath>gcmonitor/GCMonitor.dll</FilePath>
  </MandatoryDllFile>
</MandatoryPlugins>
```
------------------------------------------------------------------------------------------

Here you can list the forbidden plugins. People with those mods won't be able to connect to your server

Example:
```XML
<ForbiddenPlugins>
  <ForbiddenDllFile>
    <Text>I hate this mod! do not use it around my server!</Text>
    <FilePath>examplemodfolder/mod.dll</FilePath>
  </ForbiddenDllFile>
  <ForbiddenDllFile>
    <FilePath>examplemodfolder2/mod2.dll</FilePath>
  </ForbiddenDllFile>
</ForbiddenPlugins>
```
------------------------------------------------------------------------------------------

Here you can list the mandatory parts. People without those parts won't be able to connect to your server

Example:
```XML
<MandatoryParts>
  <MandatoryPart>
    <Text>I love this part!!</Text>
    <PartName>superpart1</PartName>
    <Link>http://www.curse.com/superpart/download</Link>
  </MandatoryPart>
  <MandatoryPart>
    <Text>This part is cool too</Text>
    <PartName>superpart2</PartName>
  </MandatoryPart>
  <MandatoryPart>
    <PartName>superpart3</PartName>
  </MandatoryPart>
</MandatoryParts>
```
------------------------------------------------------------------------------------------

Here you can list the allowed resources. If a player launch a vessel that have resources not listed here they will be sent to KSC and a popup listing the invalid resources will appear

Example:
```XML
  <AllowedResources>
    <string>LiquidFuel</string>
    <string>MonoPropellant</string>
    <string>Oxidizer</string>
    <string>SolidFuel</string>
  </AllowedResources>
```
------------------------------------------------------------------------------------------

Finally here you can specify the allowed parts on the server. Bear in mind that if a player does not have a part in his game that is listed here they **WILL NOT see that vessel** as you can't load a vessel with parts that you don't have!

Also, if a player launch a vessel that have parts not listed here they will be sent to KSC and a popup listing the invalid parts will appear

```XML
<AllowedParts>
  <string>StandardCtrlSrf</string>
</AllowedParts>
```