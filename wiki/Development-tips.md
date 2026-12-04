LMP uses many standard windows libraries that KSP does not include for example:
- System.Data
- System.Runtime.Serialization
- System.Threading
- System.Transactions

KSP will require them upon start so in this case, install Unity 2019.4.18f1 and pick the correct dlls from there and copy them to External/Dependencies

Usually the folder to pick the dlls in unity is:  
`C:\Program Files\Unity\Editor\Data\Mono\lib\mono\unity`

-----

If you are going to start 2 instances of KSP the output_log file will be overwritten as 2 instances will be writing to the same path `C:\Users\YOURUSERNAME\AppData\LocalLow\Squad\Kerbal Space Program\output_log.txt`.  

This can make the _debug port_ text in the main window unreliable.  
In order to fix it add the parameter `-logFile "C:\Kerbal Space Program\output_log.txt"` to a shortcut to your KSP.exe.  
This will force unity to write the output_log.txt to another location and you will have 2 independent output_log.txt files

-----

- Avoid doing multithread logic when receiveing a message as race conditions might appear (messages are recycled)
- Systems must be aware of themselves only. If you need to call a function of another system, consider making an event and then subscribe to it on the target system