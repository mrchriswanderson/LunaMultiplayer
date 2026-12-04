### Concepts:

Most of the parts in KSP implement modules. Those modules have fields that define the state of a part.

For example, a solar panel implements the `ModuleDeployablePart` and that module has the field `deployState` that defines if the panel is extended or not.
When LMP starts, it reads the XML part configuration files and it will trigger an event and send it to the other players every time a field that is defined in the XML changes it's value.

Also, every part module implement **events**. Those are the functions that are executed whenever you press a button in the right mouse button menu of a part.

You must also tell LMP trough the XML which functions you want to relay to the other players whenever they are called.

### Module sync in LMP

Every time a part change is detected it will be displayed in the log.  

Log line example:  
**[LMP]: Field {fieldName} in module {module.moduleName} from part {module.part.flightID} has a new BOOL value of {newValue}.**  
**[LMP]: Part sync method {methodName} in module {module.moduleName} from part {module.part.flightID} was called.**

### Customizations

You can customize a module and specify the fields (and their interval) that you want to transmit to other players.
To do it, you need to edit or create a file `NAMEOFTHEMODULE.xml` located in the path `KSP\GameData\LunaMultiPlayer\PartSync`

### Example

Let's say that you want to sync the retractable ladders of KSP.

First of all you need to know which fields you want to sync with the other players. 
If you look at it's code, you'll see that only the field `StateName` has the attribute `[KSPField(isPersistant=true)]`. This means that this field is **stored in the vessel file** so whenever you load the vessel the ladder is shown as retracted/deployed based on the last state you left it. This means that we must relay it to the other players! As otherwise if they load our vessel they won't see if our ladder is retracted or extended

If this field changed way too often we can add a `MaxIntervalInMs` so we don't collapse the network but as it's not the case we can remove it

```XML
<?xml version="1.0"?>
<ModuleDefinition xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
    <Fields>
        <FieldDefinition>
            <FieldName>StateName</FieldName>
            <!--<MaxIntervalInMs>100</MaxIntervalInMs> We can set this if the field changes too fast -->
        </FieldDefinition>
    </Fields>
</ModuleDefinition>
```
Bear in mind that the `<MaxIntervalInMs>` field must be specified in **milliseconds**

Now we must sync the events that are triggered.  
This way we will force the other players to replay the KSPEvent.  
Looking at the code we see that we need to sync the method "Extend" and "Retract" of the `RetractableLadder` module as those are the only methods that have the `[KSPEvent]` attribute. 

This will leave the XML like:

```XML
<?xml version="1.0"?>
<ModuleDefinition xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
    <Fields>
        <FieldDefinition>
            <FieldName>StateName</FieldName>
        </FieldDefinition>
    </Fields>
    <Methods>
        <MethodDefinition>
            <MethodName>Extend</MethodName>
        </MethodDefinition>
        <MethodDefinition>
            <MethodName>Retract</MethodName>
        </MethodDefinition>
    </Methods>
</ModuleDefinition>
```

### Final notes

- It's a good practice to write an XML comment explaining what a field does and why it has been customized
- The custom XML is read just when you start KSP and the loading screen is rendered.
- If there's any error while reading the XML file the whole module customization will be ignored and an error will be shown in the log.
- If you consider that a field of a module should be ignored or you have a better interval for a part field, please feel free to do a pull request to the [specific file](../blob/master/LmpClient/ModuleStore/XML/), feel free to add customizations for mod part modules or bundle them with your mod plugin
- Feel free to check out existing module customizations if you need more examples