KSP was designed for single player so some of the behaviors that you experience in LMP might be different from the single player experience.

## Reverting

The default reverting functionality on KSP implies going back in time. Whenever you spawn a vessel from the editor the game is saved and when you press "revert" that quicksave is loaded.

On LMP we cannot go back in time as that would create time paradoxes so our "revert to flight" functionality implies removing the vessel you're flying at that moment from the server and spawn it again. When "reverting to the editor" we just remove it from the server and give you back the funds if you're in career mode.

This way of working implies a limitation. We cannot allow you to revert vessels from other players or when spectating so **if you enter in a vessel from the track station or you switch to another vessel you won't be able to revert**.

## Quickloading

Loading a savegame implies going back in time. This doesn't make any sense in a multiplayer game since the time must be synced across all the players.

## Pausing

You can't pause an online game. That's not how multiplayer works.

## Tourist contracts

Tourist contracts in career mode are currently not supported. They are somewhat difficult to sync across players, as they involve having kerbals in the roster. They are currently disabled, but we're working on implementing compatibility.

## Rescue contracts

Rescue contracts, like Tourist contracts, are quite difficult to synchronise between players.
They're also disabled, but again, we're working on implementing compatibility.
There's more details [here](https://github.com/LunaMultiplayer/LunaMultiplayer/issues/226#issuecomment-431831526) if you want to learn more.

## Ground Deployables

Ground deployables currently aren't synchronised with the server, so they disappear after a while and won't be seen by other players.
We haven't gotten around to disabling them yet, since our time is better spent on making them work.
There's more details [here](https://github.com/LunaMultiplayer/LunaMultiplayer/issues/308) if you want to learn more.
