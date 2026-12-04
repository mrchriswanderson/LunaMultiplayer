## Methodology:

All mods listed in the CSV file have been tested using this standardised test,
any additions to this list will need to have been tested using this methodology to
ensure reproducibility and reliability. Testing will be carried out for each major build
or when I have sufficient time, mods should be re-tested every major Luna Multiplayer build or
on  a regular basis.

### Overview:
```
1: Install onto fresh client the subject mod and Luna  
2: Make a copy of client folder  
3: Run the 2 clients simultaneously  
4: Launch server and connect both clients  
5: Carry out visual test  
6: Carry out function test  
7: Carry out persistence test  
```

### Visual test: (best carried out on runway)
```
1: Using one client create a craft containing the subject parts
2: Launch and exit safety bubble, remain close to spawn position
3: Using the other client create a craft, this will be the observer so 
   it's composition is fairly irrelevant
4: Launch the second client and leave safety bubble
5: With both clients visible carry out all animations etc of the modded parts on craft 1
6: While that is going on watch with client 2 and confirm all is functioning
```
### Function test: (best carried out on runway)
```
1: Using the same setup as the visual test carryout all interactions possible on
2: Launch and exit safety bubble, remain close to spawn position
3: Test collisions by either using object thrower or driving client 2 into craft 1
```
### Persistence test: (only relevant in mods introducing new mechanics)
```
1: Using same setup as previous tests
2: Modify/update the state of the mechanic in question on craft 1
3: Using client 2 switch to craft 1 and check the update has been maintained
4: Exit the crafts (back to space centre or tracking station)
5: Return with client 2 to craft 1 and confirm the update has been maintained
```