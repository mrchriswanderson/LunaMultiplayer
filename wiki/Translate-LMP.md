If you want to add a new language to LMP:

1) Go to `C:\Kerbal Space Program\GameData\LunaMultiplayer\Localization`
2) Create a new folder with the language name
3) Start KSP
4) On the LMP settings screen, select your new language
5) Close KSP

After this, you should have several XML files inside the folder you've created before. Now it's just a matter of editing them.

### CAUTION

- Be sure to respect the [XML format!](https://en.wikipedia.org/wiki/XML) Do not leave tags without closing!
- Do not enter empty trailing spaces neither before or after a XML tag:

Ex:  
This is fine: `<Title>Test</Title>`   
This is wrong: `<Title> Test</Title>`   
This is wrong aswell: `<Title>Test </Title>`  

Once you've finished, you should open KSP and check that everything is fine.  
Feel free to do a push request with your new language or tell us about it on the #localization channel of our [discord chat](https://discord.gg/wKVMhWQ)