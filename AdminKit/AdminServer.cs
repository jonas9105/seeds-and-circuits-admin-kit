using System;
using System.Collections.Generic;
using System.Linq;
using SeedsAndCircuits;
using SeedsAndCircuits.Mods;
using SeedsAndCircuits.Player;
using Unity.Netcode;
using UnityEngine;

namespace AdminKit
{
    // The server side of the admin window: who has it open, what they're sent, and the changes they ask for. Every change
    // is checked against the asker's own permissions, the same ones the chat commands need.
    public sealed partial class AdminKit
    {
        internal const string MenuPermission = "adminkit.menu";
        const string GetMessage = "admin.get";
        const string CloseMessage = "admin.close";
        const string DoMessage = "admin.do";
        const string StateMessage = "admin.state";
        const string SaidMessage = "admin.said";
        const string NoMessage = "admin.no";

        // Clients with the window open.
        readonly HashSet<ulong> _watchers = new HashSet<ulong>();
        bool _statePending;

        void RegisterServerMessages()
        {
            OnMessage(GetMessage, m =>
            {
                if (!IsServer)
                    return;
                if (!_serving || _book == null || !Permissions.Has(PlayerIdOf(m.Sender), MenuPermission))
                {
                    SendToClient(m.Sender, NoMessage, "");
                    return;
                }
                _watchers.Add(m.Sender);
                SendState(m.Sender);
            });
            OnMessage(CloseMessage, m => _watchers.Remove(m.Sender));
            OnMessage(DoMessage, m =>
            {
                if (!IsServer || !_serving || _book == null)
                    return;
                AdminRequest request;
                try
                {
                    request = Json.FromJson<AdminRequest>(m.Text);
                }
                catch (Exception)
                {
                    return;
                }
                if (request == null || !_watchers.Contains(m.Sender))
                    return;
                string said = Do(m.Sender, request);
                if (!string.IsNullOrEmpty(said))
                    SendToClient(m.Sender, SaidMessage, said);
                _statePending = true;
            });
            // Bans and the whitelist also change from chat commands.
            ServerAccessList.Changed += AccessChanged;     // unhooked in OnUnload
        }

        void AccessChanged() => _statePending = true;

        /// <summary>Sends fresh state to everyone with the window open (after changes, joins and leaves).</summary>
        void UpdateWatchers()
        {
            if (!_statePending || !_serving)
                return;
            _statePending = false;
            foreach (ulong client in _watchers.ToArray())
            {
                if (!Permissions.Has(PlayerIdOf(client), MenuPermission))
                {
                    _watchers.Remove(client);
                    SendToClient(client, NoMessage, "");
                    continue;
                }
                SendState(client);
            }
        }

        static string PlayerIdOf(ulong clientId)
        {
            foreach (PlayerSpawn p in PlayerSpawn.All)
                if (p != null && p.IsSpawned && p.OwnerClientId == clientId)
                    return p.PlayerId;
            // Not spawned yet: nobody (null would mean the server itself, which may do anything).
            return "?";
        }

        void SendState(ulong client) => SendToClient(client, StateMessage, Json.ToJson(StateFor(client)));

        AdminState StateFor(ulong client)
        {
            string asker = PlayerIdOf(client);
            var state = new AdminState
            {
                mayRanks = Permissions.Has(asker, Permissions.Command("rank")),
                mayKick = Permissions.Has(asker, Permissions.Command("kick")),
                mayBan = Permissions.Has(asker, Permissions.Command("ban")),
                mayUnban = Permissions.Has(asker, Permissions.Command("unban")),
                mayWhitelist = Permissions.Has(asker, Permissions.Command("whitelist")),
                maySpawn = Permissions.Has(asker, Permissions.Command("setspawn")),
                spawn = _spawn,
                book = _book,
                whitelistOn = ServerAccessList.WhitelistOn,
            };
            foreach (PlayerSpawn p in PlayerSpawn.All)
            {
                if (p == null || !p.IsSpawned || string.IsNullOrEmpty(p.PlayerId))
                    continue;
                state.players.Add(new OnlinePlayer
                {
                    id = p.PlayerId, name = p.DisplayName, clientId = p.OwnerClientId, host = p.IsHostPlayer,
                    you = p.OwnerClientId == client,
                });
            }
            state.players.Sort((x, y) => string.Compare(x.name, y.name, StringComparison.OrdinalIgnoreCase));
            foreach (KeyValuePair<string, ServerAccessList.Ban> b in ServerAccessList.Bans)
                state.bans.Add(new BannedPlayer { id = b.Key, name = b.Value.Name, reason = b.Value.Reason, since = b.Value.Since });
            state.bans.Sort((x, y) => y.since.CompareTo(x.since));
            foreach (KeyValuePair<string, string> w in ServerAccessList.Whitelist)
                state.whitelist.Add(new OnlinePlayer { id = w.Key, name = w.Value });
            state.whitelist.Sort((x, y) => string.Compare(x.name, y.name, StringComparison.OrdinalIgnoreCase));
            if (state.mayRanks)
            {
                var descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (Permissions.Info info in Permissions.Known)
                    descriptions[info.Name] = info.Description;
                foreach (string name in Tellable().Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                    state.permissions.Add(new PermissionInfo { name = name, description = descriptions.TryGetValue(name, out string d) ? d : CommandHelp(name) });
            }
            else
            {
                state.book = new RankBook { defaultRank = _book.defaultRank, ranks = _book.ranks, members = new List<Member>() };
            }
            return state;
        }

        static string CommandHelp(string permission)
        {
            const string prefix = "command.";
            if (!permission.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return "";
            string name = permission.Substring(prefix.Length);
            foreach (SeedsAndCircuits.DebugConsole.ConsoleCommand c in SeedsAndCircuits.DebugConsole.DebugConsole.Commands)
                if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                    return "/" + c.Name + "  " + c.Help;
            return "/" + name;
        }

        /// <summary>Makes the change if the asker may; returns what to tell them (null = nothing).</summary>
        string Do(ulong client, AdminRequest r)
        {
            string asker = PlayerIdOf(client);
            bool May(string command) => Permissions.Has(asker, Permissions.Command(command));
            RankBook book = _book;
            switch (r.op)
            {
                case "setRank":
                {
                    if (!May("rank"))
                        return "You may not change ranks.";
                    Rank rank = book.Find(r.b);
                    if (string.IsNullOrEmpty(r.a) || rank == null)
                        return null;
                    book.members.RemoveAll(m => m.id == r.a);
                    if (!string.Equals(rank.name, book.defaultRank, StringComparison.OrdinalIgnoreCase))
                        book.members.Add(new Member { id = r.a, name = string.IsNullOrEmpty(r.c) ? r.a : r.c, rank = rank.name });
                    Changed();
                    return null;
                }
                case "createRank":
                {
                    if (!May("rank"))
                        return "You may not change ranks.";
                    string name = (r.a ?? "").Trim();
                    if (name.Length == 0 || name.Contains(' '))
                        return "Name it with one word.";
                    if (book.Find(name) != null)
                        return $"There is a {name} already.";
                    book.ranks.Add(new Rank { name = name, parent = book.Find(r.b)?.name ?? book.defaultRank });
                    Changed();
                    return null;
                }
                case "deleteRank":
                {
                    if (!May("rank"))
                        return "You may not change ranks.";
                    Rank rank = book.Find(r.a);
                    if (rank == null)
                        return null;
                    if (string.Equals(rank.name, book.defaultRank, StringComparison.OrdinalIgnoreCase))
                        return "Everyone else has this rank. Pick another for them first.";
                    book.ranks.Remove(rank);
                    book.members.RemoveAll(m => string.Equals(m.rank, rank.name, StringComparison.OrdinalIgnoreCase));
                    foreach (Rank child in book.ranks.Where(c => string.Equals(c.parent, rank.name, StringComparison.OrdinalIgnoreCase)))
                        child.parent = rank.parent;
                    Changed();
                    return null;
                }
                case "parent":
                {
                    if (!May("rank"))
                        return "You may not change ranks.";
                    Rank rank = book.Find(r.a);
                    if (rank == null)
                        return null;
                    Rank parent = book.Find(r.b);
                    for (Rank up = parent; up != null; up = book.Find(up.parent))
                        if (up == rank)
                            return $"{parent.name} already inherits {rank.name}.";
                    rank.parent = parent?.name;
                    Changed();
                    return null;
                }
                case "colour":
                {
                    if (!May("rank"))
                        return "You may not change ranks.";
                    Rank rank = book.Find(r.a);
                    if (rank == null || r.b == null || !ColorUtility.TryParseHtmlString(r.b, out _))
                        return null;
                    rank.colour = r.b;
                    Changed();
                    return null;
                }
                case "default":
                {
                    if (!May("rank"))
                        return "You may not change ranks.";
                    Rank rank = book.Find(r.a);
                    if (rank == null)
                        return null;
                    book.defaultRank = rank.name;
                    book.members.RemoveAll(m => string.Equals(m.rank, rank.name, StringComparison.OrdinalIgnoreCase));
                    Changed();
                    return null;
                }
                case "permission":
                {
                    // b = the permission, c = "allow", "deny" or "unset".
                    if (!May("rank"))
                        return "You may not change ranks.";
                    Rank rank = book.Find(r.a);
                    string permission = (r.b ?? "").Trim().TrimStart('-');
                    if (rank == null || permission.Length == 0)
                        return null;
                    rank.permissions.RemoveAll(p => string.Equals(p.TrimStart('-'), permission, StringComparison.OrdinalIgnoreCase));
                    if (r.c == "allow")
                        rank.permissions.Add(permission);
                    else if (r.c == "deny")
                        rank.permissions.Add("-" + permission);
                    Changed();
                    return null;
                }
                case "kick":
                {
                    if (!May("kick"))
                        return "You may not kick players.";
                    PlayerSpawn target = Online(r.a);
                    if (target == null)
                        return null;
                    if (target.IsHostPlayer || target.OwnerClientId == client)
                        return target.IsHostPlayer ? "That's the host." : "That's you.";
                    NetworkManager.Singleton.DisconnectClient(target.OwnerClientId, "You were kicked.");
                    return $"Kicked {target.DisplayName}.";
                }
                case "ban":
                {
                    // a = player id (or a name / id typed in), b = reason.
                    if (!May("ban"))
                        return "You may not ban players.";
                    string text = (r.a ?? "").Trim();
                    if (text.Length == 0)
                        return null;
                    PlayerSpawn target = Online(text) ?? PlayerSpawn.All.FirstOrDefault(p =>
                        p != null && p.IsSpawned && string.Equals(p.DisplayName, text, StringComparison.OrdinalIgnoreCase));
                    if (target != null && (target.IsHostPlayer || target.OwnerClientId == client))
                        return target.IsHostPlayer ? "That's the host." : "That's you.";
                    string id = target != null ? target.PlayerId : book.members.FirstOrDefault(m =>
                        string.Equals(m.name, text, StringComparison.OrdinalIgnoreCase))?.id ?? text;
                    string name = target != null ? target.DisplayName : book.members.FirstOrDefault(m => m.id == id)?.name ?? text;
                    ServerAccessList.AddBan(id, name, r.b);
                    if (target != null)
                        NetworkManager.Singleton.DisconnectClient(target.OwnerClientId, ServerAccessList.Refusal(id));
                    return $"Banned {name}.";
                }
                case "unban":
                    if (!May("unban"))
                        return "You may not unban players.";
                    ServerAccessList.RemoveBan(r.a);
                    return null;
                case "whitelistOn":
                    if (!May("whitelist"))
                        return "You may not change the whitelist.";
                    ServerAccessList.SetWhitelistOn(r.a == "on");
                    return null;
                case "whitelistAdd":
                {
                    if (!May("whitelist"))
                        return "You may not change the whitelist.";
                    string text = (r.a ?? "").Trim();
                    if (text.Length == 0)
                        return null;
                    PlayerSpawn target = Online(text) ?? PlayerSpawn.All.FirstOrDefault(p =>
                        p != null && p.IsSpawned && string.Equals(p.DisplayName, text, StringComparison.OrdinalIgnoreCase));
                    ServerAccessList.AddToWhitelist(target != null ? target.PlayerId : text, target != null ? target.DisplayName : text);
                    return null;
                }
                case "whitelistRemove":
                    if (!May("whitelist"))
                        return "You may not change the whitelist.";
                    ServerAccessList.RemoveFromWhitelist(r.a);
                    return null;
                case "spawnSet":
                {
                    if (!May("setspawn"))
                        return "You may not change the spawn.";
                    PlayerSpawn me = Online(asker);
                    if (me == null)
                        return null;
                    SetSpawnAt(me);
                    return null;
                }
                case "spawnClear":
                    if (!May("setspawn"))
                        return "You may not change the spawn.";
                    _spawn.set = false;
                    SpawnChanged();
                    return null;
                case "spawnRadius":
                {
                    if (!May("setspawn"))
                        return "You may not change the spawn.";
                    if (!float.TryParse(r.a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float radius) ||
                        float.IsNaN(radius))
                        return null;
                    _spawn.radius = Mathf.Clamp(radius, 0f, MaxSpawnRadius);
                    SpawnChanged();
                    return null;
                }
                case "spawnOption":
                {
                    // a = "protect", "noPvp" or "respawn", b = "on" or "off".
                    if (!May("setspawn"))
                        return "You may not change the spawn.";
                    bool on = r.b == "on";
                    if (r.a == "protect")
                        _spawn.protect = on;
                    else if (r.a == "noPvp")
                        _spawn.noPvp = on;
                    else if (r.a == "respawn")
                        _spawn.respawn = on;
                    else
                        return null;
                    SpawnChanged();
                    return null;
                }
                default:
                    return null;
            }
        }

        static PlayerSpawn Online(string playerId)
        {
            foreach (PlayerSpawn p in PlayerSpawn.All)
                if (p != null && p.IsSpawned && p.PlayerId == playerId)
                    return p;
            return null;
        }
    }
}
