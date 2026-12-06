using System;
using System.Collections.Generic;
using System.Linq;
using SeedsAndCircuits;
using SeedsAndCircuits.DebugConsole;
using SeedsAndCircuits.Mods;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AdminKit
{
    // The admin window (F7 or /admin): players, ranks, bans and the whitelist on icon tabs down its left edge. It only
    // shows what the server sends and asks the server for every change; the server checks the asker may.
    public sealed partial class AdminKit
    {
        const int PlayersTab = 0, RanksTab = 1, BansTab = 2, WhitelistTab = 3, SpawnTab = 4;

        // How far round the spawn is protected (m); /setspawn takes any distance.
        static readonly float[] Radii = { 0f, 16f, 32f, 64f, 128f, 256f };

        // A rank's colour is picked from these (a colour set with /rank colour shows as its hex).
        static readonly (string name, string hex)[] Colours =
        {
            ("Cream", "#e8e4d4"), ("Ember", "#f08a3c"), ("Gold", "#e0a458"), ("Mint", "#7fc8a9"), ("Moss", "#8fbf5a"),
            ("Sky", "#7fb2e0"), ("Lilac", "#b59be0"), ("Rose", "#e07f9b"), ("Red", "#e6524c"), ("Stone", "#8e8b7c"),
        };

        static readonly string[] PermissionChoices = { "Inherit", "Allow", "Deny" };

        InputAction _openKey;
        ModWindow _window;
        ModUIBox[] _pages;
        AdminState _state;
        string _rank;           // the rank open on the Ranks tab
        string _filter = "";    // the Ranks tab's permission search
        string _banName = "", _banReason = "";

        void SetUpWindow()
        {
            _openKey = AddKey("Admin", "<Keyboard>/f7");
            OnMessage(StateMessage, m =>
            {
                try
                {
                    _state = Json.FromJson<AdminState>(m.Text);
                }
                catch (Exception e)
                {
                    LogError("Bad admin state: " + e.Message);
                    return;
                }
                if (_window != null && _window.Visible)
                    Rebuild();
            });
            OnMessage(SaidMessage, m => ModUI.Message("Admin", m.Text));
            OnMessage(NoMessage, _ =>
            {
                bool wasOpen = _window != null && _window.Visible;
                _state = null;
                _window?.Hide();
                if (wasOpen || _opening)
                    ModUI.Message("Admin", "You may not use the admin window here.");
                _opening = false;
            });
        }

        bool _opening;

        void UpdateWindow()
        {
            if (_openKey != null && _openKey.WasPressedThisFrame())
                OpenWindow();
            // The window shows once the server has sent what to show.
            if (_opening && _state != null)
            {
                _opening = false;
                MakeWindow();
                _window.Show();
                Rebuild();
            }
        }

        [ConsoleCommandAttribute("admin", "Opens the Admin Kit window.", Local = true, Everyone = true, Chat = true)]
        static void AdminCommand(ConsoleArgs args)
        {
            AdminKit kit = s_Instance;
            if (kit == null)
                return;
            if (!kit.IsServer && !kit.IsClient)
            {
                args.Error("The admin window is for servers.");
                return;
            }
            kit.OpenWindow();
        }

        void OpenWindow()
        {
            if (_window != null && _window.Visible)
            {
                _window.Hide();
                return;
            }
            if (!IsServer && !IsClient)
            {
                ModUI.Message("Admin", "The admin window is for servers.");
                return;
            }
            _state = null;
            _opening = true;
            SendToServer(GetMessage, "");
        }

        void MakeWindow()
        {
            if (_window != null)
                return;
            _window = ModUI.InventoryWindow(this, sideTabs: true);
            _window.Size = new Vector2(980f, 720f);
            _pages = new[]
            {
                _window.AddTab("Players", LoadTexture("Icons/Players.png")),
                _window.AddTab("Ranks", LoadTexture("Icons/Ranks.png")),
                _window.AddTab("Bans", LoadTexture("Icons/Bans.png")),
                _window.AddTab("Whitelist", LoadTexture("Icons/Whitelist.png")),
                _window.AddTab("Spawn", LoadTexture("Icons/Spawn.png")),
            };
            _window.Hidden += () =>
            {
                _state = null;
                SendToServer(CloseMessage, "");
            };
        }

        void CloseWindow()
        {
            _opening = false;
            _state = null;
            _window?.Hide();
        }

        void Ask(string op, string a = null, string b = null, string c = null) =>
            SendToServer(DoMessage, Json.ToJson(new AdminRequest { op = op, a = a, b = b, c = c }));

        // ------------------------------------------------------------------ pages

        void Rebuild()
        {
            if (_window == null || _state == null)
                return;
            foreach (ModUIBox page in _pages)
                page.Clear();
            BuildPlayers(_pages[PlayersTab]);
            BuildRanks(_pages[RanksTab]);
            BuildBans(_pages[BansTab]);
            BuildWhitelist(_pages[WhitelistTab]);
            BuildSpawn(_pages[SpawnTab]);
        }

        string[] RankNames => _state.book.ranks.Select(r => r.name).ToArray();

        Rank RankOf(string playerId)
        {
            RankBook book = _state.book;
            Member m = book.members.FirstOrDefault(x => x.id == playerId);
            return book.Find(m?.rank) ?? book.Find(book.defaultRank);
        }

        static string Coloured(Rank rank, string text) => rank == null ? text : $"<color={rank.colour}>{text}</color>";

        void BuildPlayers(ModUIBox page)
        {
            page.Header("Players");
            string[] ranks = RankNames;
            foreach (OnlinePlayer p in _state.players)
            {
                Rank rank = RankOf(p.id);
                string label = Coloured(rank, p.name) + (p.host ? "  <color=#8e8b7c>host</color>" : p.you ? "  <color=#8e8b7c>you</color>" : "");
                bool canAct = !p.host && !p.you && (_state.mayKick || _state.mayBan);
                if (!_state.mayRanks || p.host)
                {
                    // Nothing to pick: the name and rank, with Kick / Ban when allowed.
                    ModUIButtonRow row = page.ButtonRow($"{label}  <color=#8e8b7c>{rank?.name}</color>", null, null);
                    OnlinePlayer shown = p;
                    UnityEngine.UI.Button first = null;
                    if (canAct)
                        first = AddKickBan(row, p);
                    AddCopyButton(row, shown.id, first);
                    continue;
                }
                // The rank dropdown, with Copy ID, Kick and Ban beside it in the row's control (the field narrows for them).
                OnlinePlayer player = p;
                ModUIDropdown pick = page.Dropdown(label, ranks, Array.IndexOf(ranks, rank?.name), i => Ask("setRank", player.id, ranks[i], player.name));
                if (pick.field == null)
                    continue;
                Transform control = pick.field.transform.parent;
                CopyButton(ModUI.Button(control, "", () => CopyId(player.id)), pick.field);
                if (!canAct)
                    continue;
                if (_state.mayKick)
                    Small(ModUI.ConfirmButton(control, "Kick", () => Ask("kick", player.id)), pick.field);
                if (_state.mayBan)
                    Small(ModUI.ConfirmButton(control, "Ban", () => Ask("ban", player.id)), pick.field);
            }
            // Players with a rank who aren't here.
            List<Member> away = _state.book.members.Where(m => _state.players.All(p => p.id != m.id)).ToList();
            if (away.Count == 0 || !_state.mayRanks)
                return;
            page.Space();
            page.Header("Away");
            foreach (Member m in away.OrderBy(m => m.name, StringComparer.OrdinalIgnoreCase))
            {
                Member member = m;
                ModUIDropdown pick = page.Dropdown(Coloured(_state.book.Find(m.rank), m.name), ranks, Array.IndexOf(ranks, _state.book.Find(m.rank)?.name ?? _state.book.defaultRank),
                    i => Ask("setRank", member.id, ranks[i], member.name));
                if (pick.field != null)
                    CopyButton(ModUI.Button(pick.field.transform.parent, "", () => CopyId(member.id)), pick.field);
            }
        }

        Texture2D _copyIcon;

        /// <summary>A square button with the copy icon (tooltip "Copy ID"), as tall as <paramref name="field"/> when given.</summary>
        void CopyButton(UnityEngine.UI.Button button, Component field)
        {
            if (_copyIcon == null)
                _copyIcon = LoadTexture("Icons/Copy.png");
            var rect = (RectTransform)button.transform;
            float height = field != null ? ((RectTransform)field.transform).sizeDelta.y : rect.sizeDelta.y;
            if (height <= 0f)
                height = 44f;
            if (!button.TryGetComponent(out UnityEngine.UI.LayoutElement e))
                e = button.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            e.minWidth = e.preferredWidth = height + 8f;
            e.flexibleWidth = 0f;
            if (field != null)
            {
                e.minHeight = e.preferredHeight = height;
                e.flexibleHeight = 0f;
                rect.sizeDelta = new Vector2(height + 8f, height);
            }
            foreach (TMPro.TMP_Text text in button.GetComponentsInChildren<TMPro.TMP_Text>(true))
                text.gameObject.SetActive(false);
            if (_copyIcon != null)
            {
                _copyIcon.filterMode = FilterMode.Point;
                var go = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.RawImage));
                go.layer = button.gameObject.layer;
                var r = (RectTransform)go.transform;
                r.SetParent(button.transform, false);
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
                r.sizeDelta = new Vector2(32f, 32f);
                var image = go.GetComponent<UnityEngine.UI.RawImage>();
                image.texture = _copyIcon;
                image.raycastTarget = false;
            }
            var tip = button.gameObject.AddComponent<SeedsAndCircuits.Inventory.UI.ButtonTooltip>();
            tip.title = "Copy ID";
        }

        /// <summary>Puts a player id on the clipboard (for server.json's admins, bans and the console).</summary>
        static void CopyId(string id)
        {
            GUIUtility.systemCopyBuffer = id ?? "";
            ModUI.Message("Admin", "Player ID copied");
        }

        /// <summary>A narrow button beside a row's field, as tall as the field.</summary>
        static void Small(UnityEngine.UI.Button button, Component field)
        {
            if (!button.TryGetComponent(out UnityEngine.UI.LayoutElement e))
                e = button.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            e.minWidth = e.preferredWidth = 104f;
            e.flexibleWidth = 0f;
            float height = field != null ? ((RectTransform)field.transform).sizeDelta.y : 0f;
            if (height <= 0f)
                height = 44f;
            e.minHeight = e.preferredHeight = height;
            e.flexibleHeight = 0f;
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
        }

        /// <summary>Kick and Ban buttons on the row; returns the first one made (null when none).</summary>
        UnityEngine.UI.Button AddKickBan(ModUIButtonRow row, OnlinePlayer p)
        {
            UnityEngine.UI.Button first = null;
            if (_state.mayKick)
                first = row.AddButton("Kick", () => Ask("kick", p.id), confirm: true);
            if (_state.mayBan)
            {
                UnityEngine.UI.Button ban = row.AddButton("Ban", () => Ask("ban", p.id), confirm: true);
                first ??= ban;
            }
            return first;
        }

        /// <summary>The copy button on a button row, placed before <paramref name="before"/> (the row's first other button).</summary>
        void AddCopyButton(ModUIButtonRow row, string id, UnityEngine.UI.Button before)
        {
            UnityEngine.UI.Button copy = row.AddButton("", () => CopyId(id));
            CopyButton(copy, null);
            if (before != null)
                copy.transform.SetSiblingIndex(before.transform.GetSiblingIndex());
        }

        void BuildRanks(ModUIBox page)
        {
            RankBook book = _state.book;
            if (!_state.mayRanks)
            {
                page.Header("Ranks");
                foreach (Rank r in book.ranks)
                    page.Text(Coloured(r, r.name));
                return;
            }
            string[] ranks = RankNames;
            Rank rank = book.Find(_rank) ?? book.Find(book.defaultRank) ?? book.ranks.FirstOrDefault();
            if (rank == null)
                return;
            _rank = rank.name;
            page.Dropdown("Rank", ranks, Array.IndexOf(ranks, rank.name), i =>
            {
                _rank = ranks[i];
                Rebuild();
            });
            page.Input("New rank", "", text =>
            {
                if (string.IsNullOrWhiteSpace(text))
                    return;
                _rank = text.Trim();
                Ask("createRank", _rank, rank.name);
            }, "One word");

            page.Header(Coloured(rank, rank.name));
            string[] parents = new[] { "Nothing" }.Concat(ranks.Where(n => n != rank.name)).ToArray();
            page.Dropdown("Inherits", parents, string.IsNullOrEmpty(rank.parent) ? 0 : Math.Max(0, Array.IndexOf(parents, book.Find(rank.parent)?.name)),
                i => Ask("parent", rank.name, i == 0 ? null : parents[i]));
            int colour = Array.FindIndex(Colours, c => string.Equals(c.hex, rank.colour, StringComparison.OrdinalIgnoreCase));
            string[] colourNames = Colours.Select(c => $"<color={c.hex}>{c.name}</color>").ToArray();
            if (colour < 0)
            {
                colourNames = colourNames.Append($"<color={rank.colour}>{rank.colour}</color>").ToArray();
                colour = colourNames.Length - 1;
            }
            page.Choice("Colour", colourNames, colour, i =>
            {
                if (i < Colours.Length)
                    Ask("colour", rank.name, Colours[i].hex);
            });
            bool isDefault = string.Equals(rank.name, book.defaultRank, StringComparison.OrdinalIgnoreCase);
            page.Toggle("Default", isDefault, on =>
            {
                if (on)
                    Ask("default", rank.name);
                else
                    Rebuild();      // pick another rank for them instead
            });
            if (!isDefault)
                page.ButtonRow("Delete rank", "Delete", () => Ask("deleteRank", rank.name), confirm: true);

            page.Space();
            page.Header("Permissions");
            page.Input("Search", _filter, null, "Name or command").Changed += text =>
            {
                _filter = text ?? "";
                RebuildPermissions();
            };
            // A column of its own, so the search can refill it without rebuilding the page (and losing the field's focus).
            var holder = new GameObject("Permissions", typeof(RectTransform));
            holder.layer = page.Content.gameObject.layer;
            holder.transform.SetParent(page.Content, false);
            _permissionRows = new ModUIBox((RectTransform)holder.transform);
            var column = holder.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;
            column.spacing = page.Content.TryGetComponent(out UnityEngine.UI.VerticalLayoutGroup pageColumn) ? pageColumn.spacing : 6f;
            RebuildPermissions();

            List<Member> members = book.members.Where(m => string.Equals(m.rank, rank.name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (members.Count == 0)
                return;
            page.Space();
            page.Header("Players");
            foreach (Member m in members.OrderBy(m => m.name, StringComparer.OrdinalIgnoreCase))
            {
                Member member = m;
                page.ButtonRow(m.name, "Remove", () => Ask("setRank", member.id, book.defaultRank, member.name));
            }
        }

        ModUIBox _permissionRows;

        void RebuildPermissions()
        {
            if (_permissionRows == null || _state == null)
                return;
            Rank rank = _state.book.Find(_rank);
            if (rank == null)
                return;
            _permissionRows.Clear();
            IEnumerable<PermissionInfo> shown = new[] { new PermissionInfo { name = "*", description = "Everything" } }.Concat(_state.permissions);
            string filter = _filter.Trim();
            foreach (PermissionInfo p in shown)
            {
                if (filter.Length > 0 && p.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (p.description ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                string own = rank.permissions.FirstOrDefault(x => string.Equals(x.TrimStart('-'), p.name, StringComparison.OrdinalIgnoreCase));
                int index = own == null ? 0 : own.StartsWith("-") ? 2 : 1;
                // Commands by their chat name, the rest by what they allow (the search finds both by name too).
                string label = p.name == "*" ? "Everything"
                    : p.name.StartsWith("command.", StringComparison.OrdinalIgnoreCase) ? "/" + p.name.Substring("command.".Length)
                    : string.IsNullOrEmpty(p.description) ? p.name : p.description;
                PermissionInfo permission = p;
                _permissionRows.Choice(label, PermissionChoices, index, i =>
                    Ask("permission", rank.name, permission.name, i == 1 ? "allow" : i == 2 ? "deny" : "unset"));
            }
        }

        void BuildBans(ModUIBox page)
        {
            page.Header("Bans");
            if (_state.mayBan)
            {
                page.Input("Player", _banName, null, "Name or player id").Changed += t => _banName = t ?? "";
                ModUIInput reason = page.Input("Reason", _banReason, null, "Optional");
                reason.Changed += t => _banReason = t ?? "";
                // The Ban button sits beside the reason (the field narrows for it).
                Small(ModUI.ConfirmButton(reason.field.transform.parent, "Ban", () =>
                {
                    if (string.IsNullOrWhiteSpace(_banName))
                        return;
                    Ask("ban", _banName.Trim(), _banReason.Trim());
                    _banName = _banReason = "";
                }), reason.field);
                page.Space();
            }
            if (_state.bans.Count == 0)
            {
                page.Text("Nobody is banned.", muted: true);
                return;
            }
            foreach (BannedPlayer b in _state.bans)
            {
                string since = DateTimeOffset.FromUnixTimeSeconds(b.since).ToLocalTime().ToString("yyyy-MM-dd");
                string name = string.IsNullOrEmpty(b.name) ? b.id : b.name;
                string label = $"{name}  <color=#8e8b7c>{since}{(string.IsNullOrEmpty(b.reason) ? "" : "  " + b.reason)}</color>";
                BannedPlayer ban = b;
                ModUIButtonRow row = page.ButtonRow(label, null, null);
                // The row's other buttons are copies of its first: the plain one first, the copy button made after it.
                UnityEngine.UI.Button unban = _state.mayUnban ? row.AddButton("Unban", () => Ask("unban", ban.id)) : null;
                AddCopyButton(row, ban.id, unban);
            }
        }

        void BuildWhitelist(ModUIBox page)
        {
            page.Header("Whitelist");
            if (_state.mayWhitelist)
            {
                page.Toggle("Only listed players may join", _state.whitelistOn, on => Ask("whitelistOn", on ? "on" : "off"));
                page.Input("Add player", "", text => Ask("whitelistAdd", text), "Name or player id");
                page.Space();
            }
            else
            {
                page.Text(_state.whitelistOn ? "Only listed players may join." : "Anyone may join.", muted: true);
            }
            foreach (OnlinePlayer w in _state.whitelist)
            {
                OnlinePlayer listed = w;
                string name = string.IsNullOrEmpty(w.name) ? w.id : w.name;
                ModUIButtonRow row = page.ButtonRow(name, null, null);
                UnityEngine.UI.Button remove = _state.mayWhitelist ? row.AddButton("Remove", () => Ask("whitelistRemove", listed.id)) : null;
                AddCopyButton(row, listed.id, remove);
            }
        }

        void BuildSpawn(ModUIBox page)
        {
            SpawnSettings spawn = _state.spawn ?? new SpawnSettings();
            page.Header("Spawn");
            string where = spawn.set ? Place(spawn) : "<color=#8e8b7c>Not set</color>";
            if (!_state.maySpawn)
            {
                page.ButtonRow(where, null, null);
                return;
            }
            // Where new players come in: set it where you stand.
            ModUIButtonRow row = page.ButtonRow(where, "Set Here", () => Ask("spawnSet"));
            if (!spawn.set)
                return;
            row.AddButton("Clear", () => Ask("spawnClear"), confirm: true);
            page.Toggle("Respawn here without a bed", spawn.respawn, on => Ask("spawnOption", "respawn", on ? "on" : "off"));

            page.Space();
            page.Header("Protection");
            // A distance set with /setspawn that isn't one of the choices shows as itself.
            List<float> radii = Radii.ToList();
            int picked = radii.FindIndex(r => Mathf.Approximately(r, spawn.radius));
            if (picked < 0)
            {
                radii.Add(spawn.radius);
                radii.Sort();
                picked = radii.IndexOf(spawn.radius);
            }
            string[] names = radii.Select(r => r <= 0f ? "Off" : $"{r:0} m").ToArray();
            page.Choice("Distance", names, picked, i =>
                Ask("spawnRadius", radii[i].ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if (spawn.radius <= 0f)
                return;
            page.Toggle("No building", spawn.protect, on => Ask("spawnOption", "protect", on ? "on" : "off"));
            page.Toggle("No fighting", spawn.noPvp, on => Ask("spawnOption", "noPvp", on ? "on" : "off"));
        }
    }
}
