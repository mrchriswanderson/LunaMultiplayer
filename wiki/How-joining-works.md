# How joining works

What happens when your game joins a server of this fork, who is in charge of what, and how far the server trusts what each game sends. This page is the overview; [Joining: technical details](./Joining-a-server-technical) has every step with the code behind it.

## Who is who

- **Your game (the client):** KSP with LunaMultiplayer. It shows you the shared universe and sends the server what you change in it.
- **The server:** keeps the shared universe (craft, kerbals, career records, time) and passes each game's changes on to the others. It is always up; games come and go.
- **The master game (optional, this fork):** a KSP game the server names in `MasterPlayerName`, normally always connected. It keeps the server's time: any game behind the newest time is moved forward to it at its next safe moment. In a career it also holds the contract lock (it makes and ends the offers). With `RefuseJoinWithoutMaster` no other game may join while it is away.
- **Not the same thing:** upstream LMP's "[Master server](./Master-server)" is the public list of servers, which has nothing to do with the master game.

## What happens when you join

1. **The door.** Your game connects with the server's password and LMP's version. The server checks the player name (length, characters, not already on, not banned or reserved), whether it is full, this fork's release (`MinimumGameRelease`), the warp protocol, whether spectators are allowed, and, with a master game set, whether the master game is connected. A game on another build of the same release is let in with a warning.
2. **The rules.** The server sends its settings and, with mod control on, its list of allowed parts and mods. Your game checks its own mods against that list and leaves if they do not match.
3. **The universe.** The server sends the time (the newest one, or the one you left at), every kerbal, every craft your game does not have yet, the career's records (contracts, science, funds, buildings, research, strategies and the rest) and who holds which lock.
4. **A fresh game.** Your game builds its KSP game from what the server sent: the mode and difficulty, the clock, the kerbals and the records. **Nothing from your own saved copy is uploaded**; your save is overwritten with the server's universe. Only the flag you picked is sent.
5. **Catching up in time.** On a server with a master game, a game behind the newest time is moved forward by itself at its next safe moment (not in the air, not with the throttle open, not while a program flies).
6. **Holding back while loading (release r4).** Craft arrive a few per frame after the Space Center opens. Until every craft the server sent has loaded, your game neither fails nor completes any contract, does not update offers the server holds, and puts science stations back only once all their parts are there. Without this, a half-loaded game once failed contracts whose craft had not arrived yet, and wiped science stations for everyone.

## What the server trusts today

LunaMultiplayer was built for players only, with no game in charge, so its server is mainly a keeper and a relay: **for most data the last game to send wins.** It checks who you are at the door and who sends a lock request or a chat line; after that, a game that has the password is largely trusted.

What it does check or keep, on top of that:

| What | How it is protected |
| --- | --- |
| Joining | password, name, version, release, master game present (above) |
| Locks | a lock request must come from the player it names; with a master game set, only the master game may hold the contract lock (r4) |
| Spectators | a spectator's changes are dropped: it watches and changes nothing |
| Funds, science, reputation | this fork's games send changes, which the server adds up, so two games' changes do not overwrite each other (a game on an older client still sends a total, which replaces the server's) |
| Science subjects and records | the higher value is kept; research is only ever added |
| Contracts | a goal the server holds as met or failed for good stays so; expired offers are dropped (r4) |
| Kerbals | a kerbal aboard a stored craft cannot be marked Missing by a game that has not loaded that craft yet; a lost kerbal cannot come back before the server's respawn time (r4) |
| Science stations | the server keeps a station's parts that a game's copy lacks, while those parts are still on a craft (r4) |
| Craft | a craft another player is flying cannot be removed by someone else; with mod control on, a craft with parts not allowed is not stored (it is still passed on, and each game leaves it out when it loads it) |

What it does **not** check today: whether the game sending a craft or a record has an up-to-date copy of it. A whole craft (its parts, fuel, crew and orbit) is stored as the last game sent it, and the server does not compare game times: a game that is behind in time, or one that was away for a while, can still send an older copy of something. Each game limits itself to the craft it is responsible for (see the [Lock system](./Lock-system)), and the guards above cover the cases met in testing, but the server itself does not enforce it.

## Coming back after a while

- Your game starts from the server's universe, not from what it had: anything that changed while you were away is what you see.
- You are moved forward to the newest time (with a master game), so you do not act from the past for long.
- While your game loads, the holds of step 6 keep it from deciding things about craft it has not loaded yet.
- Until the planned ownership below is in, avoid flying or changing a craft that another player changed while your game is still behind them in time: your older copy would replace theirs. `/sync` (or the master game's forced sync) first.

## Planned: one owner for everything

A later release is to make the server the referee and the master game the owner of everything no player is using: a player asks to own a craft or a station and the master game hands it over; every change carries a token and its game time, and the server refuses a change from a game that does not own the object or that is older than what it has; a game that joins sends nothing until its copy has been checked. The details will be on this page when it is built.

## See also

- [Joining: technical details](./Joining-a-server-technical): each step and each check, with the code
- [Lock system](./Lock-system), [Timewarp](./Timewarp), [About this fork](./About-this-fork)
