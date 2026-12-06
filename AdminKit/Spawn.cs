using System;
using System.Collections.Generic;
using System.Globalization;
using SeedsAndCircuits;
using SeedsAndCircuits.Building;
using SeedsAndCircuits.DebugConsole;
using SeedsAndCircuits.Inventory;
using SeedsAndCircuits.Mods;
using SeedsAndCircuits.Player;
using UnityEngine;

namespace AdminKit
{
    /// <summary>
    /// The server's spawn: where it is, how far round it is protected, and what the protection covers. Kept by the
    /// server (saved with the world, each world has its own) and sent to every player, so their own machines refuse
    /// with the same answer.
    /// </summary>
    [Serializable]
    public sealed class SpawnSettings
    {
        /// <summary>A spawn is set (the rest means nothing without it).</summary>
        public bool set;
        /// <summary>Where players stand (feet) and which way they face.</summary>
        public float x, y, z, yaw;
        /// <summary>How far round the spawn is protected (m, a column of any height). 0 = nothing is.</summary>
        public float radius = 32f;
        /// <summary>Inside, only players with <c>adminkit.spawn.build</c> build, break, dig and open chests.</summary>
        public bool protect = true;
        /// <summary>Players can't hurt each other while either of them is inside.</summary>
        public bool noPvp = true;
        /// <summary>Players without a bed come back to life here (off = the game's usual walk away).</summary>
        public bool respawn;

        public Vector3 Position => new Vector3(x, y, z);

        /// <summary>The place is within the protected distance of the spawn (any height).</summary>
        public bool Covers(Vector3 p)
        {
            if (!set || radius <= 0f)
                return false;
            float dx = p.x - x, dz = p.z - z;
            return dx * dx + dz * dz <= radius * radius;
        }
    }

    // The spawn: new players come in at it, and the land round it is protected (no building, no opening chests, no
    // fighting). /setspawn and the admin window's Spawn tab set it; /spawn goes there.
    public sealed partial class AdminKit
    {
        internal const string SpawnBuildPermission = "adminkit.spawn.build";
        const string SpawnMessage = "spawn";
        const string SpawnData = "spawn";
        const string ProtectedText = "The spawn is protected.";
        internal const float MaxSpawnRadius = 512f;

        SpawnSettings _spawn = new SpawnSettings();

        void SetUpSpawn()
        {
            AddPermission(SpawnBuildPermission, "Build at the spawn");

            BuildPermissions.Add(SpawnBuildRule);
            WhenTurnedOff(() => BuildPermissions.Remove(SpawnBuildRule));
            UseRules.Add(SpawnUseRule);
            WhenTurnedOff(() => UseRules.Remove(SpawnUseRule));
            AddDamageRule(SpawnDamageRule);
            SetFirstSpawn(FirstSpawn);
            SetBedlessRespawn(BedlessRespawn);

            // Players: the server's spawn, whenever it changes.
            OnMessage(SpawnMessage, m =>
            {
                if (IsServer)
                    return;
                try
                {
                    _spawn = Json.FromJson<SpawnSettings>(m.Text) ?? new SpawnSettings();
                }
                catch (Exception e)
                {
                    LogError("Couldn't read the spawn the server sent: " + e.Message);
                }
            });
        }

        void LoadSpawn()
        {
            _spawn = WorldData.Get(SpawnData, new SpawnSettings()) ?? new SpawnSettings();
            _spawn.radius = Mathf.Clamp(_spawn.radius, 0f, MaxSpawnRadius);
            SendToClients(SpawnMessage, Json.ToJson(_spawn));
        }

        public override void OnSavingWorld()
        {
            if (_serving)
                WorldData.Set(SpawnData, _spawn);
        }

        /// <summary>The spawn changed (server): tell every player and everyone with the window open.</summary>
        void SpawnChanged()
        {
            WorldData.Set(SpawnData, _spawn);
            SendToClients(SpawnMessage, Json.ToJson(_spawn));
            _statePending = true;
        }

        // ------------------------------------------------------------------ rules (every machine)

        /// <summary>The server asks the ranks; a player's own machine knows what the server told it they have.</summary>
        bool MayBuildAtSpawn(string playerId) =>
            IsServer ? Permissions.Has(playerId, SpawnBuildPermission) : Permissions.LocalHas(SpawnBuildPermission);

        string SpawnBuildRule(Vector3 position, string playerId) =>
            _spawn.protect && _spawn.Covers(position) && !MayBuildAtSpawn(playerId) ? ProtectedText : null;

        string SpawnUseRule(int objectId, string playerId)
        {
            if (!_spawn.protect || !_spawn.set || objectId <= 0 || !PlacedProps.TryGet(objectId, out PlacedProps.Entry entry))
                return null;
            // Chests only: doors, gates and stations at the spawn stay open to everyone.
            return _spawn.Covers(entry.Position) && IsChest(entry.ItemId) && !MayBuildAtSpawn(playerId) ? ProtectedText : null;
        }

        static readonly Dictionary<string, bool> s_Chest = new Dictionary<string, bool>(StringComparer.Ordinal);

        static bool IsChest(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
                return false;
            if (s_Chest.TryGetValue(itemId, out bool known))
                return known;
            GameObject prefab = ItemCatalog.Get(itemId)?.PlacePrefab;
            bool yes = prefab != null && prefab.GetComponentInChildren<StorageContainer>(true) != null;
            s_Chest[itemId] = yes;
            return yes;
        }

        /// <summary>No fighting at the spawn: a player's blow does nothing while they or their target stand in it.</summary>
        float SpawnDamageRule(in DamageRules.Hit hit)
        {
            if (!hit.ByPlayer || !_spawn.noPvp || !_spawn.set)
                return hit.Amount;
            if (_spawn.Covers(hit.Position) || hit.Attacker != null && _spawn.Covers(hit.Attacker.transform.position))
                return 0f;
            return hit.Amount;
        }

        // ------------------------------------------------------------------ where players come in (server)

        bool FirstSpawn(string playerId, out Vector3 feet, out float yaw)
        {
            feet = _spawn.Position;
            yaw = _spawn.yaw;
            return _serving && _spawn.set;
        }

        bool BedlessRespawn(string playerId, out Vector3 feet, out float yaw)
        {
            feet = _spawn.Position;
            yaw = _spawn.yaw;
            return _serving && _spawn.set && _spawn.respawn;
        }

        /// <summary>Puts the spawn where this player stands, facing the way they face (server).</summary>
        void SetSpawnAt(PlayerSpawn player)
        {
            Vector3 feet = player.Feet;
            _spawn.set = true;
            _spawn.x = feet.x;
            _spawn.y = feet.y;
            _spawn.z = feet.z;
            _spawn.yaw = player.transform.eulerAngles.y;
            SpawnChanged();
        }

        static string Place(SpawnSettings s) =>
            string.Format(CultureInfo.InvariantCulture, "{0:0}, {1:0}, {2:0}", s.x, s.y, s.z);

        // ------------------------------------------------------------------ commands (server)

        /// <summary>The spawn's settings on a running server, or null (and the caller is told why).</summary>
        static AdminKit ServingKit(ConsoleArgs args)
        {
            AdminKit kit = s_Instance;
            if (kit != null && kit._serving)
                return kit;
            args.Error("The spawn is kept by the server.");
            return null;
        }

        /// <summary>The player who typed the command (the host's own from its chat or console).</summary>
        static PlayerSpawn CallingPlayer(ConsoleArgs args)
        {
            Transform t = DebugConsole.FindPlayer();
            PlayerSpawn player = t != null ? t.GetComponentInParent<PlayerSpawn>() : null;
            if (player == null)
                args.Error("That needs a player in the world.");
            return player;
        }

        [ConsoleCommandAttribute("setspawn", "Sets the server's spawn where you stand. 'clear' removes it.",
            Usage = "[protected distance in m | clear]", Chat = true)]
        static void SetSpawnCommand(ConsoleArgs args)
        {
            AdminKit kit = ServingKit(args);
            if (kit == null)
                return;
            if (string.Equals(args.String(0), "clear", StringComparison.OrdinalIgnoreCase))
            {
                kit._spawn.set = false;
                kit.SpawnChanged();
                args.Print("The server has no spawn now.");
                return;
            }
            PlayerSpawn player = CallingPlayer(args);
            if (player == null)
                return;
            if (args.Has(0))
                kit._spawn.radius = Mathf.Clamp(args.Float(0), 0f, MaxSpawnRadius);
            kit.SetSpawnAt(player);
            args.Print(kit._spawn.radius > 0f
                ? $"The spawn is at {Place(kit._spawn)}, protected {kit._spawn.radius:0} m round it."
                : $"The spawn is at {Place(kit._spawn)}.");
        }

        [ConsoleCommandAttribute("spawn", "Takes you to the server's spawn.", Chat = true)]
        static void SpawnCommand(ConsoleArgs args)
        {
            AdminKit kit = ServingKit(args);
            if (kit == null)
                return;
            if (!kit._spawn.set)
            {
                args.Error("The server has no spawn. /setspawn makes one.");
                return;
            }
            PlayerSpawn player = CallingPlayer(args);
            if (player == null)
                return;
            player.MoveTo(kit._spawn.Position, kit._spawn.yaw);
        }
    }
}
