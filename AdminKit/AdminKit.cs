using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SeedsAndCircuits;
using SeedsAndCircuits.DebugConsole;
using SeedsAndCircuits.Mods;
using SeedsAndCircuits.Player;
using UnityEngine;

namespace AdminKit
{
    /// <summary>
    /// Ranks and the spawn for servers. The server keeps the ranks (ModData/official.adminkit/ranks.json, shared by every world it
    /// hosts) and answers the game's permission checks with them, so every mod that asks
    /// <see cref="Permissions.Has"/> follows the ranks. Each player is told what they have, so chat help and Tab
    /// completion offer the commands their rank gives them.
    /// </summary>
    public sealed partial class AdminKit : Mod
    {
        const string RanksFile = "ranks.json";
        const string PermsMessage = "perms";
        const float SyncEvery = 1f;

        static AdminKit s_Instance;

        RankBook _book;
        bool _serving;
        float _nextSync;
        // What each client was last told (so nothing is sent when nothing changed).
        readonly Dictionary<ulong, string> _sent = new Dictionary<ulong, string>();

        public override void OnLoad()
        {
            s_Instance = this;
            AddPermission(MenuPermission, "Open the admin window");
            RegisterServerMessages();
            SetUpWindow();
            SetUpSpawn();
            // Client: the server tells us what our rank allows.
            OnMessage(PermsMessage, m =>
            {
                if (!IsServer)
                    Permissions.SetLocal(m.Text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
            });
        }

        public override void OnUnload()
        {
            ServerAccessList.Changed -= AccessChanged;
            Permissions.ClearProvider(Info.Id);
            s_Instance = null;
        }

        public override void OnWorldLoaded()
        {
            if (!IsServer)
                return;
            _book = LoadBook();
            _sent.Clear();
            _serving = true;
            SetPermissionsProvider(Answer);
            LoadSpawn();
        }

        public override void OnWorldUnloaded()
        {
            CloseWindow();
            _serving = false;
            _sent.Clear();
            _watchers.Clear();
            _spawn = new SpawnSettings();
            Permissions.ClearProvider(Info.Id);
            if (!IsServer)
                Permissions.SetLocal(null);
        }

        public override void OnPlayerJoined(ulong clientId)
        {
            _statePending = true;
            // Their machine refuses building and fighting at the spawn with the server's own answer.
            if (_serving)
                SendToClient(clientId, SpawnMessage, Json.ToJson(_spawn));
        }

        public override void OnPlayerLeft(ulong clientId)
        {
            _sent.Remove(clientId);
            _watchers.Remove(clientId);
            _statePending = true;
        }

        public override void OnCloseScreen() => CloseWindow();

        bool? Answer(string playerId, string permission) => _book?.Answer(playerId, permission);

        public override void OnUpdate()
        {
            UpdateWindow();
            if (!_serving)
                return;
            UpdateWatchers();
            if (Time.unscaledTime < _nextSync)
                return;
            _nextSync = Time.unscaledTime + SyncEvery;
            SyncClients();
        }

        // ------------------------------------------------------------------ telling players

        /// <summary>Every permission a player could be told about: the registered ones and every admin chat command.</summary>
        static IEnumerable<string> Tellable()
        {
            foreach (Permissions.Info info in Permissions.Known)
                yield return info.Name;
            foreach (ConsoleCommand c in DebugConsole.Commands)
                if (c.Chat && !c.Everyone && !c.Hidden)
                    yield return Permissions.Command(c.Name);
        }

        void SyncClients()
        {
            List<string> names = Tellable().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (PlayerSpawn p in PlayerSpawn.All)
            {
                // The host may do everything anyway; players the game doesn't know yet wait.
                if (p == null || !p.IsSpawned || p.IsHostPlayer || string.IsNullOrEmpty(p.PlayerId))
                    continue;
                string text = string.Join("\n", names.Where(n => Permissions.Has(p.PlayerId, n)));
                if (_sent.TryGetValue(p.OwnerClientId, out string last) && last == text)
                    continue;
                _sent[p.OwnerClientId] = text;
                SendToClient(p.OwnerClientId, PermsMessage, text);
            }
        }

        // ------------------------------------------------------------------ saving

        string BookPath => Path.Combine(DataFolder, RanksFile);

        RankBook LoadBook()
        {
            try
            {
                if (File.Exists(BookPath))
                {
                    RankBook book = Json.FromJson<RankBook>(File.ReadAllText(BookPath));
                    if (book != null && book.ranks != null && book.ranks.Count > 0)
                    {
                        book.members ??= new List<Member>();
                        return book;
                    }
                }
            }
            catch (Exception e)
            {
                LogError($"{RanksFile} is unreadable, starting from the default ranks: {e.Message}");
                TryKeepBroken();
            }
            RankBook fresh = RankBook.Starting();
            Save(fresh);
            return fresh;
        }

        void TryKeepBroken()
        {
            try
            {
                File.Copy(BookPath, BookPath + ".broken", true);
            }
            catch (Exception)
            {
                // Nothing to keep.
            }
        }

        void Save(RankBook book)
        {
            try
            {
                File.WriteAllText(BookPath, Json.ToJson(book, pretty: true));
            }
            catch (Exception e)
            {
                LogError($"Couldn't save {RanksFile}: {e.Message}");
            }
        }

        /// <summary>The ranks changed: save them and let everything that asks know.</summary>
        void Changed()
        {
            Save(_book);
            Permissions.NotifyChanged();
            _nextSync = 0f;
            _statePending = true;
        }
    }
}
