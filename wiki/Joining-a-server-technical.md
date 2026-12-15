# Joining a server: technical details

For contributors and server admins who want to follow a join through the code: each step, who sends what, and what the server checks against what it simply stores. The plain-words version is [How joining works](./How-joining-works).

The code read for this page is the work branch `r4` at commit `53c9a1a1`; paths are from the repository's root. "(r3)" marks what the released r3 already has; "(r4)" what comes with release r4 (in test). Every change this fork made carries a `FORK:` comment naming it (see [About this fork](./About-this-fork#finding-a-change-in-the-code)).

## 1. The connection and the handshake

| Order | Check | Result when it fails | Code |
| --- | --- | --- | --- |
| 1 | The server's password, when the network connection is approved, before any LMP message | connection refused | `Server/Server/LidgrenServer.cs` |
| 2 | LMP's version (major.minor) on every message; any message but the handshake before the game is authenticated | disconnected | `Server/Server/MessageReceiver.cs`, `LmpCommon/LmpVersioning.cs` |
| 3 | Server full | refused | `Server/System/HandshakeSystem.cs`, `Server/System/HandshakeSystemValidator.cs` |
| 4 | `MinimumGameRelease`: the fork release the game reports (r4) | refused, with the reason | `HandshakeSystemValidator.cs` |
| 5 | `MinimumWarpProtocol`: warp turns (r4) | refused, with the reason | `HandshakeSystemValidator.cs` |
| 6 | Player name: length and characters, not already connected, not reserved | refused | `HandshakeSystemValidator.cs` |
| 7 | Banned (by the id the game reports) | refused | `HandshakeSystemValidator.cs` |
| 8 | `AllowSpectators` for a game joining as a spectator (r3) | refused | `HandshakeSystemValidator.cs` |
| 9 | With `MasterPlayerName` set: the master game connected (`RefuseJoinWithoutMaster`, r3); a spectator skips this check | refused ("try again shortly") | `HandshakeSystemValidator.cs` |
| 10 | Another build of the same release | let in with a warning (the game shows it; the AI bridge reports it) | `HandshakeSystem.cs`, `HandshakeSystemValidator.cs` |

The release, build, role and id are what the game says about itself; the server has no way to verify them.

The handshake reply carries the server's mod control setting and its mod file. The **game** checks its own installed mods against that file and disconnects itself if they do not match (`LmpClient/Systems/Handshake/HandshakeMessageHandler.cs`); the server does not check the game's mods. When the master game completes its handshake, the server gives it the Contract and AsteroidComet locks (`HandshakeSystem.cs`, r4).

## 2. The sync phases

The game walks through `ClientState` in `LmpClient/Systems/Network/NetworkSystem.cs`, asking the server for each part of the universe in turn:

| Phase | What happens | Code |
| --- | --- | --- |
| Settings | the server sends its settings; the game checks only its terrain quality against them | `Server/Message/SettingsMsgReader.cs`, `LmpClient/Systems/SettingsSys/SettingsSystem.cs` |
| Kerbals | the server sends every kerbal file it has | `Server/System/KerbalSystem.cs` |
| Vessels | the game sends the ids of the craft it already has (VesselSync); the server sends every stored craft not on that list | `LmpClient/Systems/VesselSyncSys/VesselSyncMessageSender.cs`, `Server/Message/VesselMsgReader.cs` |
| Time | the server sends its subspaces (each player's time); the game starts in the newest one, or in the one it left at if that is older (r4) | `Server/System/WarpSystemSender.cs`, `LmpClient/Systems/Warp/WarpEvents.cs` |
| Colours, flags, players | each sent by the server | (each system's sender) |
| Scenarios | the career's records: contracts, science, funds, buildings, research, strategies and the rest | `Server/System/ScenarioSystem.cs` |
| Locks | every lock and its holder | `Server/System/LockSystemSender.cs` |

## 3. Starting the game

`LmpClient/MainSystem.cs` creates a **new, blank** KSP game: the mode and difficulty from the server, the clock from the subspace's time, then the server's kerbals and scenarios; it then saves it over the local `persistent.sfs`. Nothing from the game's own saved copy is uploaded at the join. The only thing a joining game sends of its own is the flag it has picked; its craft files stay local.

The craft then load a few per frame after the Space Center opens. In r4 the game holds back while they load (section 6).

## 4. After the join: what the server does with each kind of write

| What a game sends | What the server checks | How it is stored | Code |
| --- | --- | --- | --- |
| A whole craft (its proto: parts, resources, crew, orbit) | not a craft deleted earlier; not empty; with mod control on, every part allowed (else it is not stored, though still relayed) | replaced whole: the last copy received wins | `Server/Message/VesselMsgReader.cs`, `Server/System/Vessel/VesselDataUpdater.cs` |
| A craft's position | none | relayed always; stored only when the sender is in the newest subspace, every few seconds at most | `Server/Message/VesselMsgReader.cs`, `Server/System/Vessel/VesselPositionDataUpdater.cs` |
| Flight state, resources, part fields, action groups, fairings | the craft exists and was not deleted | stored and relayed | `Server/System/Vessel/*DataUpdater.cs` |
| Docking | none | the docked craft is removed from the store | `Server/Message/VesselMsgReader.cs` |
| Removing a craft | refused when another player holds its control lock | removed | `Server/Message/VesselMsgReader.cs` |
| A kerbal | a Missing for a kerbal aboard a stored craft is refused and the stored kerbal sent back (r3, completed in r4); with `CrewRespawnSeconds`, a lost kerbal brought back before its time is refused (r4) | its file is replaced | `Server/System/KerbalSystem.cs`, `Server/System/CrewRespawnSystem.cs` |
| A career record (scenario) | none | replaced whole, except: contracts keep the goals the server holds as met or failed for good (r4); science stations keep stations and parts a game's copy lacks while their parts are on a stored craft (r4) | `Server/System/Scenario/ScenarioBaseDataUpdater.cs`, `Server/System/Scenario/ScenarioDeployedScience.cs` |
| Funds, science points, reputation | none | a change is added to the server's total (r3); a total from an older client replaces it | `Server/System/ShareFundsSystem.cs` and its science and reputation twins |
| Science subjects, records | none | the higher value is kept (r3) | `Server/System/Scenario/ScenarioScienceSubjectDataUpdater.cs`, `Server/System/Scenario/ScenarioAchievementsDataUpdater.cs` |
| Research | none | a node, once researched, stays | `Server/System/Scenario/ScenarioTechnologyDataUpdater.cs` |
| Contracts | none on the server (the game itself sends only what its contract lock allows) | replaced by contract id; expired offers dropped (r4); an active contract takes only goals that are final (r4) | `Server/System/ShareContractsSystem.cs`, `Server/System/Scenario/ScenarioContractsDataUpdater.cs` |
| Strategies, building upgrades, part purchases, repairs | none | stored and relayed; an ended strategy is removed (r4) | `Server/System/Share*System.cs` |
| A lock request | the player named must be the sender; with a master game set, only the master game may hold the contract lock, and only it holds the asteroid lock while it is online (r4) | granted or refused | `Server/Message/LockSystemMsgReader.cs`, `Server/System/LockSystemSender.cs` |
| Chat | the sender's name must match | relayed | `Server/Message/ChatMsgReader.cs` |
| Flags, craft files | flag names checked against a pattern, kept in the sender's folder; craft files rate-limited, a player deletes only their own | stored | `Server/System/FlagSystem.cs`, `Server/System/CraftLibrarySystem.cs` |

**A spectator** (r3) has every change dropped on arrival: craft (except asking for them), locks (except the spectator lock), warps (except moving to a subspace), records and kerbals (except asking for them), and the career's shared progress. Chat, flags and craft files still go through. Code: `LmpCommon/PlayerRoles.cs`, `Server/Server/MessageReceiver.cs`.

## 5. Time: a game behind the others

- The server never reads the game time of what it receives. Apart from storing positions (section 4), every change is applied at once and relayed to every game, whatever its subspace (`Server/Server/MessageQueuer.cs`).
- A **receiving** game holds a craft's update until its own clock reaches the update's time (`LmpClient/Systems/VesselProtoSys/VesselProtoSystem.cs`); a game ahead applies it at once.
- A new subspace (a warp's end) is held back for the warp gate, warp turns, shared alarms and checkpoints (r4, `Server/System/WarpSystemReceiver.cs`); a time older than the newest is not refused.
- **Forced sync** (r3, with a master game): the server tells each game behind the newest time to move forward, and repeats it every `ForceSyncRepeatSeconds` (`Server/System/ForcedSyncSystem.cs`); the game moves at its next safe moment. It is a request the game carries out, not something the server enforces.
- In r4 a game that is in flight takes a craft's newer orbit from the server when the copy it holds is more than 10 m away from it (`LmpClient/VesselUtilities/VesselLoader.cs`).

So nothing on the server itself stops a game that is behind in time from replacing a newer craft or record with an older copy. What limits it today: each game sends only the craft it holds the update lock for ([Lock system](./Lock-system)), the forced sync keeps games close in time, and the guards in sections 4 and 6.

## 6. The join holds in the game (r4)

| Hold | What it does | Code |
| --- | --- | --- |
| Contract checks | from the join until every craft the server sent has loaded (and nothing new for 3 s; at most 120 s): no contract or goal is failed or completed in this game, active contracts are not updated, and offers the server holds are neither updated nor withdrawn by this game; changes received from other games still apply | `LmpClient/Systems/ShareContracts/ContractJoinHold.cs`, `LmpClient/Harmony/Contract_Update.cs`, `ContractParameter_SetState.cs` |
| Science stations | a station is put back only after the craft of all its parts have loaded | `LmpClient/Systems/Scenario/DeployedScienceKeeper.cs` |
| Rejoin time | a game that left in an older subspace may rejoin it rather than jump to the newest time | `LmpClient/Systems/Warp/WarpEvents.cs` |

Upstream LMP already puts back an offer the server listed that disappears in the first frame after the contracts load (`LmpClient/Systems/ShareContracts/ShareContractsEvents.cs`).

## 7. Mod control and parts

- The game checks its installed mods against the server's mod file at the handshake, and leaves if they fail (section 1).
- With mod control on, the server checks a craft's part names only when it stores the craft (`VesselDataUpdater.cs`); the craft is relayed before that (`Server/Message/VesselMsgReader.cs`), and each game leaves out parts it does not allow when it loads a craft (`LmpClient/Extensions/ProtoVesselExtension.cs`) and checks its own launches.
- The server does not check resources or craft files against the mod file.

## 8. Where the server keeps its own data over a game's

1. A Missing kerbal aboard a stored craft, and a kerbal returned before the respawn time.
2. Contract goals held as final, and longer goal lists.
3. Science stations and their parts while the parts are on a stored craft.
4. Science subjects and records (the higher value); researched nodes.
5. Funds, science and reputation sent as changes.
6. A craft with parts not allowed (not stored).
7. The contract and asteroid locks (the master game's).
8. A craft another player is flying (not removed).
9. Warp ends held back by the gate, turns, alarms and checkpoints.
10. Positions from a game not in the newest subspace (not stored).

Everything else: the last copy received wins.

## 9. What is planned

Ownership with the master game: every shared object has one owner (a player's game, or the master game for everything nobody is using); a player asks to own a craft or a station and the master game hands it over; every change carries the object's current token and its game time, and the server refuses a change from a game that does not own the object, with an old token, or older than the state it has; a joining game sends nothing until its copy has been checked; when the master game is away, nothing it owns changes. This page will describe it once it is built.

## Keeping this page current

A change to the join, to a sync phase, or to what the server checks updates this page and [How joining works](./How-joining-works) in the same change.
