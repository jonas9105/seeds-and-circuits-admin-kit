using System;
using System.Collections.Generic;
using System.Linq;
using SeedsAndCircuits;
using SeedsAndCircuits.DebugConsole;
using SeedsAndCircuits.Player;

namespace AdminKit
{
    // /rank in chat (and the console). Runs on the server; players need command.rank (admins have it).
    public sealed partial class AdminKit
    {
        static readonly string[] Subcommands =
            { "list", "info", "set", "who", "create", "delete", "allow", "deny", "unset", "parent", "colour", "default", "perms" };

        const string Usage =
            "list | info <rank> | set <player> <rank> | who <player> | create <rank> [parent] | delete <rank> | " +
            "allow <rank> <permission> | deny <rank> <permission> | unset <rank> <permission> | parent <rank> <rank|none> | " +
            "colour <rank> <#hex> | default <rank> | perms [filter]";

        [ConsoleCommandAttribute("rank", "Ranks and what they may do.", Usage = Usage, Completions = nameof(CompleteRank), Chat = true)]
        static void RankCommand(ConsoleArgs args)
        {
            AdminKit kit = s_Instance;
            if (kit == null || !kit._serving || kit._book == null)
            {
                args.Error("Ranks are kept by the server.");
                return;
            }
            string sub = args.String(0, "list").ToLowerInvariant();
            RankBook book = kit._book;
            switch (sub)
            {
                case "list":
                    foreach (Rank r in book.ranks)
                    {
                        int members = book.members.Count(m => string.Equals(m.rank, r.name, StringComparison.OrdinalIgnoreCase));
                        string tags = (string.Equals(r.name, book.defaultRank, StringComparison.OrdinalIgnoreCase) ? " (everyone else)" : "") +
                                      (string.IsNullOrEmpty(r.parent) ? "" : $", builds on {r.parent}");
                        args.Print($"<color={r.colour}>{r.name}</color>  {members} players{tags}");
                    }
                    return;
                case "info":
                {
                    Rank r = NeedRank(args, book, 1);
                    if (r == null)
                        return;
                    args.Print($"<color={r.colour}>{r.name}</color>" + (string.IsNullOrEmpty(r.parent) ? "" : $", builds on {r.parent}"));
                    args.Print(r.permissions.Count == 0 ? "Nothing of its own." : string.Join("  ", r.permissions));
                    string names = string.Join(", ", book.members.Where(m => string.Equals(m.rank, r.name, StringComparison.OrdinalIgnoreCase)).Select(m => m.name));
                    if (names.Length > 0)
                        args.Print(names);
                    return;
                }
                case "set":
                {
                    (string id, string name) = NeedPlayer(args, 1);
                    Rank r = NeedRank(args, book, 2);
                    if (id == null || r == null)
                        return;
                    book.members.RemoveAll(m => m.id == id);
                    if (!string.Equals(r.name, book.defaultRank, StringComparison.OrdinalIgnoreCase))
                        book.members.Add(new Member { id = id, name = name, rank = r.name });
                    kit.Changed();
                    args.Print($"{name} is now {r.name}.");
                    return;
                }
                case "who":
                {
                    (string id, string name) = NeedPlayer(args, 1);
                    if (id == null)
                        return;
                    args.Print($"{name} is {book.RankOf(id)?.name ?? "nothing"}.");
                    return;
                }
                case "create":
                {
                    string name = args.String(1);
                    if (string.IsNullOrWhiteSpace(name) || name.Contains(' '))
                    {
                        args.Error("Name it with one word.");
                        return;
                    }
                    if (book.Find(name) != null)
                    {
                        args.Error($"There is a {name} already.");
                        return;
                    }
                    string parent = args.String(2);
                    if (parent != null && book.Find(parent) == null)
                    {
                        args.Error($"No rank is called {parent}.");
                        return;
                    }
                    book.ranks.Add(new Rank { name = name, parent = book.Find(parent)?.name });
                    kit.Changed();
                    args.Print($"Made {name}.");
                    return;
                }
                case "delete":
                {
                    Rank r = NeedRank(args, book, 1);
                    if (r == null)
                        return;
                    if (string.Equals(r.name, book.defaultRank, StringComparison.OrdinalIgnoreCase))
                    {
                        args.Error("That's the rank everyone else has. Pick another with 'rank default' first.");
                        return;
                    }
                    book.ranks.Remove(r);
                    int moved = book.members.RemoveAll(m => string.Equals(m.rank, r.name, StringComparison.OrdinalIgnoreCase));
                    foreach (Rank child in book.ranks.Where(c => string.Equals(c.parent, r.name, StringComparison.OrdinalIgnoreCase)))
                        child.parent = r.parent;
                    kit.Changed();
                    args.Print($"Deleted {r.name}." + (moved > 0 ? $" {moved} players are {book.defaultRank} now." : ""));
                    return;
                }
                case "allow":
                case "deny":
                case "unset":
                {
                    Rank r = NeedRank(args, book, 1);
                    string permission = args.String(2);
                    if (r == null)
                        return;
                    if (string.IsNullOrEmpty(permission))
                    {
                        args.Error("Which permission? 'rank perms' lists them.");
                        return;
                    }
                    permission = permission.TrimStart('-');
                    r.permissions.RemoveAll(p => string.Equals(p.TrimStart('-'), permission, StringComparison.OrdinalIgnoreCase));
                    if (sub != "unset")
                        r.permissions.Add(sub == "deny" ? "-" + permission : permission);
                    kit.Changed();
                    args.Print(sub == "unset" ? $"{r.name} no longer says anything about {permission}." :
                               sub == "deny" ? $"{r.name} may not {permission}." : $"{r.name} may {permission}.");
                    return;
                }
                case "parent":
                {
                    Rank r = NeedRank(args, book, 1);
                    string parentName = args.String(2);
                    if (r == null)
                        return;
                    if (parentName == null || string.Equals(parentName, "none", StringComparison.OrdinalIgnoreCase))
                    {
                        r.parent = null;
                    }
                    else
                    {
                        Rank parent = NeedRank(args, book, 2);
                        if (parent == null)
                            return;
                        for (Rank up = parent; up != null; up = book.Find(up.parent))
                        {
                            if (up == r)
                            {
                                args.Error($"{parent.name} already builds on {r.name}.");
                                return;
                            }
                        }
                        r.parent = parent.name;
                    }
                    kit.Changed();
                    args.Print(r.parent == null ? $"{r.name} builds on nothing." : $"{r.name} builds on {r.parent}.");
                    return;
                }
                case "colour":
                case "color":
                {
                    Rank r = NeedRank(args, book, 1);
                    string hex = args.String(2);
                    if (r == null)
                        return;
                    if (hex == null || !UnityEngine.ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out _))
                    {
                        args.Error("Give a colour like #e0a458.");
                        return;
                    }
                    r.colour = hex.StartsWith("#") ? hex : "#" + hex;
                    kit.Changed();
                    args.Print($"<color={r.colour}>{r.name}</color>");
                    return;
                }
                case "default":
                {
                    Rank r = NeedRank(args, book, 1);
                    if (r == null)
                        return;
                    book.defaultRank = r.name;
                    book.members.RemoveAll(m => string.Equals(m.rank, r.name, StringComparison.OrdinalIgnoreCase));
                    kit.Changed();
                    args.Print($"Everyone without a rank is {r.name} now.");
                    return;
                }
                case "perms":
                {
                    string filter = args.String(1);
                    foreach (Permissions.Info info in Permissions.Known.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        if (filter == null || info.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                            args.Print($"{info.Name}  <color=#8e8b7c>{info.Description}</color>");
                    }
                    if (filter == null || "command".IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                        args.Print("<color=#8e8b7c>Chat commands are command.<name>, like command.kick.</color>");
                    return;
                }
                default:
                    args.Error($"rank {Usage}");
                    return;
            }
        }

        static Rank NeedRank(ConsoleArgs args, RankBook book, int index)
        {
            string name = args.String(index);
            Rank r = book.Find(name);
            if (r == null)
                args.Error(name == null ? "Which rank?" : $"No rank is called {name}.");
            return r;
        }

        /// <summary>Someone online (name or client id), someone the ranks know by name, or a player id as typed.</summary>
        static (string id, string name) NeedPlayer(ConsoleArgs args, int index)
        {
            string text = args.String(index);
            if (string.IsNullOrWhiteSpace(text))
            {
                args.Error("Who?");
                return (null, null);
            }
            foreach (PlayerSpawn p in PlayerSpawn.All)
            {
                if (p == null || !p.IsSpawned || string.IsNullOrEmpty(p.PlayerId))
                    continue;
                if (string.Equals(p.DisplayName, text, StringComparison.OrdinalIgnoreCase) || p.OwnerClientId.ToString() == text || p.PlayerId == text)
                    return (p.PlayerId, p.DisplayName);
            }
            Member known = s_Instance?._book?.members.FirstOrDefault(m => string.Equals(m.name, text, StringComparison.OrdinalIgnoreCase));
            return known != null ? (known.id, known.name) : (text, text);
        }

        static IEnumerable<string> CompleteRank(ConsoleCompletion c)
        {
            RankBook book = s_Instance?._book;
            if (c.ArgIndex == 0)
                return Subcommands;
            string sub = c.PreviousWords.Count > 0 ? c.PreviousWords[0].ToLowerInvariant() : "";
            IEnumerable<string> ranks = book?.ranks.Select(r => r.name) ?? Enumerable.Empty<string>();
            IEnumerable<string> players = DebugConsole.PlayerNames().Concat(book?.members.Select(m => m.name) ?? Enumerable.Empty<string>());
            switch (sub)
            {
                case "set": return c.ArgIndex == 1 ? players : c.ArgIndex == 2 ? ranks : null;
                case "who": return c.ArgIndex == 1 ? players : null;
                case "info": case "delete": case "default": return c.ArgIndex == 1 ? ranks : null;
                case "colour": case "color": return c.ArgIndex == 1 ? ranks : null;
                case "parent": return c.ArgIndex == 1 ? ranks : c.ArgIndex == 2 ? ranks.Append("none") : null;
                case "allow": case "deny": case "unset":
                    if (c.ArgIndex == 1)
                        return ranks;
                    return c.ArgIndex == 2 ? Tellable().Append("*") : null;
                default: return null;
            }
        }
    }
}
