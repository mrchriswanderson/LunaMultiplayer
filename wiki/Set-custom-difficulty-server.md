*Kerbnet: If you use "Easy" as a value for Game difficulty you won't see Kerbnet as it's disabled by default. In order to use it you must use a custom game difficulty or change to Normal, Moderate or Hard*

1) Close the server if it's already running
2) Open `GeneralSettings.xml` file and set GameDifficulty to "Custom"  
**You MUST set it to custom if you want to edit comm-net values or other advanced settings!**

```XML
  <!--Specify the gameplay difficulty of the server. Values: Easy, Normal, Moderate, Hard, Custom-->
  <GameDifficulty>Custom</GameDifficulty>
```
3) Start the server again  
4) Close the server  
5) Next to the `GeneralSettings.xml` file you should now have a `GameplaySettings.xml` file  
6) Edit the `GameplaySettings.xml` file as you want  
7) Start the server again 