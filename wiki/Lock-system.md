The idea of the lock system is to have a list of wich vessels are controled by some player and wich vessels are being updated by some other player.

There are 4 lock types.

- Asteroid
- Spectator
- Control
- Update
- Unloaded update

Asteroid Lock:
The player that has this lock is the one in charge of spawning asteroids

Spectator Lock:
This lock keeps track of which players are spectating and what vessels are the ones they are looking at.

Update Lock:
Once a player has this lock on a given vessel, he will be in charge of sending it's position and definition (parts and so on) to the server. You get this lock if you are in the LOAD distance of a vessel (20km or less by default). If you own this lock then you will forcefully get the UnloadedUpdate lock aswell

A player will try to acquire this lock once he approaches an uncontrolled vessel and that vessel is loaded into the game.
Once he depart and that vessel is unloaded, he will release the update lock.

Unloaded update Lock:
Once a player has this lock on a given vessel, he will be in charge of sending it's position to the server.
You can get this lock at any time if a vessel does not have a update lock and the unloaded update lock does not belong to another player already

Control Lock:
This lock defines what vessels are controlled by a player.
If you own the control lock of a vessel and you are actively controlling it, you also own the update lock and unloaded update lock of that vessel.