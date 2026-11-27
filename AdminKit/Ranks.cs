using System;
using System.Collections.Generic;

namespace AdminKit
{
    /// <summary>A rank: a name, who it builds on, and what it allows or denies.</summary>
    [Serializable]
    public sealed class Rank
    {
        public string name;
        /// <summary>Hex colour for names in lists and chat.</summary>
        public string colour = "#e8e4d4";
        /// <summary>The rank this one builds on (it has everything the parent has unless it says otherwise), or null.</summary>
        public string parent;
        /// <summary>Permission names. <c>build.*</c> covers everything under build, <c>*</c> everything, <c>-name</c> denies.</summary>
        public List<string> permissions = new List<string>();
    }

    /// <summary>A player with a rank other than the default one.</summary>
    [Serializable]
    public sealed class Member
    {
        public string id;
        /// <summary>The name they had when last seen (for lists; players can rename themselves).</summary>
        public string name;
        public string rank;
    }

    /// <summary>Everything the Admin Kit saves: the ranks and who has which.</summary>
    [Serializable]
    public sealed class RankBook
    {
        /// <summary>The rank of every player not listed in <see cref="members"/>.</summary>
        public string defaultRank = "default";
        public List<Rank> ranks = new List<Rank>();
        public List<Member> members = new List<Member>();

        /// <summary>The ranks a new server starts with.</summary>
        public static RankBook Starting()
        {
            var book = new RankBook();
            book.ranks.Add(new Rank { name = "default", colour = "#e8e4d4" });
            book.ranks.Add(new Rank
            {
                name = "moderator",
                colour = "#7fc8a9",
                parent = "default",
                permissions = { "command.kick", "command.ban", "command.unban" },
            });
            book.ranks.Add(new Rank { name = "admin", colour = "#e0a458", parent = "moderator", permissions = { "*" } });
            return book;
        }

        public Rank Find(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            foreach (Rank r in ranks)
                if (string.Equals(r.name, name, StringComparison.OrdinalIgnoreCase))
                    return r;
            return null;
        }

        public Member MemberOf(string playerId)
        {
            foreach (Member m in members)
                if (m.id == playerId)
                    return m;
            return null;
        }

        /// <summary>The player's rank (the default rank when they have none, or theirs was deleted).</summary>
        public Rank RankOf(string playerId)
        {
            Member m = MemberOf(playerId);
            return Find(m?.rank) ?? Find(defaultRank);
        }

        /// <summary>
        /// True / false when the player's rank (or a rank it builds on) says, null when none of them mention it. The
        /// player's own rank wins over its parents; within a rank the closest match wins (an exact name over
        /// <c>a.*</c> over <c>*</c>), and a denial over a grant that matches as closely.
        /// </summary>
        public bool? Answer(string playerId, string permission)
        {
            if (string.IsNullOrEmpty(permission))
                return null;
            var seen = new HashSet<Rank>();
            for (Rank r = RankOf(playerId); r != null && seen.Add(r); r = Find(r.parent))
            {
                if (Match(r, permission) is bool answer)
                    return answer;
            }
            return null;
        }

        static bool? Match(Rank rank, string permission)
        {
            int best = -1;
            bool answer = false;
            foreach (string raw in rank.permissions)
            {
                if (string.IsNullOrEmpty(raw))
                    continue;
                bool deny = raw[0] == '-';
                string entry = deny ? raw.Substring(1) : raw;
                int score = Score(entry, permission);
                if (score < 0)
                    continue;
                if (score > best || score == best && deny)
                {
                    best = score;
                    answer = !deny;
                }
            }
            return best >= 0 ? answer : (bool?)null;
        }

        // How closely an entry matches (higher = closer), or -1 when it doesn't.
        static int Score(string entry, string permission)
        {
            if (entry == "*")
                return 0;
            if (string.Equals(entry, permission, StringComparison.OrdinalIgnoreCase))
                return int.MaxValue;
            if (entry.EndsWith(".*", StringComparison.Ordinal))
            {
                string prefix = entry.Substring(0, entry.Length - 1); // keeps the dot
                if (permission.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return prefix.Length;
            }
            return -1;
        }
    }
}
