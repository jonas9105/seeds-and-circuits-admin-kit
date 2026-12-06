using System;
using System.Collections.Generic;

namespace AdminKit
{
    /// <summary>What the admin window shows, sent by the server to each player who has it open.</summary>
    [Serializable]
    public sealed class AdminState
    {
        /// <summary>What the player may do here (the window only offers those).</summary>
        public bool mayRanks, mayKick, mayBan, mayUnban, mayWhitelist, maySpawn;
        public RankBook book;
        public List<OnlinePlayer> players = new List<OnlinePlayer>();
        public List<BannedPlayer> bans = new List<BannedPlayer>();
        public bool whitelistOn;
        public List<OnlinePlayer> whitelist = new List<OnlinePlayer>();
        /// <summary>Every permission the server knows (the game's, every mod's, and the chat commands).</summary>
        public List<PermissionInfo> permissions = new List<PermissionInfo>();
        /// <summary>The server's spawn and what is protected round it.</summary>
        public SpawnSettings spawn = new SpawnSettings();
    }

    [Serializable]
    public sealed class OnlinePlayer
    {
        public string id;
        public string name;
        public ulong clientId;
        public bool host;
        /// <summary>The one looking at the window.</summary>
        public bool you;
    }

    [Serializable]
    public sealed class BannedPlayer
    {
        public string id;
        public string name;
        public string reason;
        /// <summary>Unix seconds.</summary>
        public long since;
    }

    [Serializable]
    public sealed class PermissionInfo
    {
        public string name;
        public string description;
    }

    /// <summary>One change asked for from the window. The server checks the asker may make it.</summary>
    [Serializable]
    public sealed class AdminRequest
    {
        public string op;
        public string a, b, c;
    }
}
