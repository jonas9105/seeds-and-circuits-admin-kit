# Admin Kit

An official, open-source mod for **Seeds & Circuits** servers. Make ranks, choose what each rank may do, and give
players a rank. Every mod that asks the game for permissions follows the ranks, so one Admin Kit covers them all.

Status 0.2. Ranks, the `/rank` command and the admin window. Invisibility and spawn protection come next.

## The admin window

Press **F7** (rebindable in Settings, Controls) or type `/admin`. It needs `adminkit.menu` (admins have it). The
window has four tabs down its left edge.

| Tab | Shows |
| --- | --- |
| Players | Who is online and their rank. Pick a rank, kick or ban, or copy a player's ID. Players with a rank who are away are listed under them |
| Ranks | Pick a rank to change what it inherits, its colour and whether it is the default rank. Allow, deny or inherit each permission (search by name or command). Make and delete ranks |
| Bans | Ban by name or player id with a reason. Unban |
| Whitelist | Turn it on or off, add and remove players |

The window only offers what your rank may do. It shows what the server sends and asks the server for every change,
and the server checks your rank each time (the same permissions as the chat commands, like `command.rank` and
`command.ban`).

## How it works

The game asks one shared question, "may this player do this?", by permission name (`world.build`, `command.kick`,
`factions.claim`). Without a ranks mod each permission falls back to its default, either everyone or admins only (the
host and players given console access with `op`). The Admin Kit answers instead, from its ranks.

- A player has one rank. Players without one have the default rank.
- A rank can build on another and gets everything that one allows, unless it says otherwise.
- `name` allows, `-name` denies, `group.*` covers everything under `group`, `*` covers everything.
- The closest match wins (an exact name over `group.*` over `*`). A rank's own entries win over the rank it inherits.
- The host can always do everything.

New servers start with three ranks. **default** (nothing extra), **moderator** (`/kick`, `/ban`, `/unban`) and
**admin** (`*`). The ranks are saved in the server's `ModData/official.adminkit/ranks.json` and shared by every world
it hosts.

Players are told what their rank allows, so chat help and Tab completion offer them the commands they may use. The
server still decides every time.

## Commands

Type them in chat with `/`, or in the console. They need `command.rank` (admins have it).

| Command | Does |
| --- | --- |
| `rank list` | Lists the ranks |
| `rank info <rank>` | What a rank allows and who has it |
| `rank set <player> <rank>` | Gives a player a rank |
| `rank who <player>` | Shows a player's rank |
| `rank create <rank> [inherits]` | Makes a rank |
| `rank delete <rank>` | Deletes a rank (its players get the default rank) |
| `rank allow <rank> <permission>` | Lets a rank do something |
| `rank deny <rank> <permission>` | Stops a rank doing something |
| `rank unset <rank> <permission>` | Removes what a rank said about a permission |
| `rank parent <rank> <rank or none>` | Sets the rank it inherits |
| `rank colour <rank> <#hex>` | Sets the rank's colour |
| `rank default <rank>` | Picks the default rank (everyone without one has it) |
| `rank perms [filter]` | Lists the permissions the game and mods know |

Anyone who can change ranks can give themselves any rank, so only give `command.rank` to people you trust.

## For other mods

You don't need the Admin Kit to use permissions. Ask the game, and your mod works with whichever ranks mod a server
runs.

```csharp
public override void OnLoad() =>
    AddPermission("mymod.claim", "Claim land", Permissions.Default.Everyone);

// On the server
if (!HasPermission(playerId, "mymod.claim"))
    return;
```

The game's mod guide (MODS.md, Permissions) explains the rest, including writing your own ranks mod.

## Building

Needs the .NET SDK. Point `GameManaged` at the game's `Seeds & Circuits_Data/Managed` folder, either on the command
line or in a `local.props` (copy `local.props.example`).

```
dotnet build AdminKit -c Release -p:GameManaged="C:/Games/Seeds & Circuits/Seeds & Circuits_Data/Managed"
```

The mod is built into `AdminKit/bin/Admin Kit/`. Copy that folder into the game's Mods folder. The mod is "both"
sided. Players joining a server that runs it get it from the server.

## Forks welcome

MIT licensed. Fork it, change it, ship your own. Give your fork its own mod id in `mod.json` so players can tell them
apart.
