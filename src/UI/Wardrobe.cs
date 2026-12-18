// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using ShiftAtMidnight.VRMAvatarMod.Networking;
using UnityEngine;
using UnityEngine.InputSystem;
using static ShiftAtMidnight.VRMAvatarMod.UI.Board;

namespace ShiftAtMidnight.VRMAvatarMod.UI;

internal sealed class Wardrobe(Session session) : IDisposable
{
    private enum Target { Mine, Default, Peer, Creatures }
    private bool editingRoach, editingDeath, editingMonsters;
    private MonsterKind monster;
    private bool DeathTab => target == Target.Creatures && editingDeath;
    private (bool Following, string Choice) creaturePreview;
    private bool editingPet;
    private string GlobalChoice => editingPet ? Settings.DefaultPet : Settings.Default;
    private Dictionary<ulong, string> Overrides => editingPet ? Settings.PetOverrides : Settings.Players;
    private string Announcement => editingPet ? session.Sync.PetId(peer) : CurrentPeer.Announced;
    private const int PageSize = 5;
    private Target target;
    private ulong peer;
    private string selected;
    private int page, peerPage;
    private Board board;
    private bool open, locker, dirty = true, wasVisible, hadCursorPermission, ownsCursor;
    private bool cameraPanel;
    private WardrobeInput input;
    private bool closing;
    public bool IsOpen => open || closing;
    public bool OwnsCameraLocks => input?.OwnsCameraLocks == true;
    private CursorLockMode previousLock;
    private PlayerManager local;
    private int lastLayout;
    private Catalog visibleCatalog;
    private Selections Settings => session.Prefs;
    private int languageRevision;
    private static string L(string key, params object[] args) => Plugin.Text.GetLocalizedText(key, args);
    private Peer CurrentPeer => session.Peers.FirstOrDefault(p => p.Id == peer);
    private string ActiveChoice => target switch
    {
        Target.Mine => editingPet ? Settings.Pet : Settings.Mine,
        Target.Creatures when editingMonsters => (session.Sync.FollowingHost ? session.DisplayedMonsters :
            MonsterChoices.Local(Settings)).For(monster),
        Target.Creatures when editingRoach && editingDeath => session.Sync.FollowingHost ? session.DisplayedRoachDeath : Settings.RoachDeath,
        Target.Creatures when editingDeath => session.Sync.FollowingHost ? session.DisplayedDeath : Settings.RatDeath,
        Target.Creatures when session.Sync.FollowingHost =>
            editingRoach ? session.DisplayedCreatures.Cockroach : session.DisplayedCreatures.Rat,
        Target.Creatures => editingRoach ? Settings.Cockroach : Settings.Rat,
        Target.Default => GlobalChoice,
        _ => Overrides.TryGetValue(peer, out var id) ? id : null
    };

    public void Update()
    {
        if (languageRevision != Plugin.LanguageRevision)
        {
            languageRevision = Plugin.LanguageRevision;
            dirty = true;
        }
        var client = ClientPlayer.Instance;
        var player = client ? client.playerMan : null;
        bool nowLocker = player && player.customizablesMenuOpen;
        if (IsOpen && ((locker && !nowLocker) || local != player)) Release();
        if (nowLocker != locker) { locker = nowLocker; dirty = true; }
        if (closing)
        {
            input?.Block();
            return;
        }
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f8Key.wasPressedThisFrame)
        {
            if (open) Close(); else Open(player);
        }
        else if (open && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) Close();

        if (open)
        {
            input?.Block();
            if (ownsCursor)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            if (target == Target.Peer && CurrentPeer == null) Focus(Target.Default);
            if (target == Target.Creatures && creaturePreview != (session.Sync.FollowingHost, ActiveChoice))
                Focus(Target.Creatures);
            if (visibleCatalog != session.Library)
            {
                visibleCatalog = session.Library;
                Focus(target, peer);
            }
            var layout = new HashCode();
            layout.Add(session.Library);
            layout.Add(session.Scanning);
            layout.Add(session.Sync.Connected);
            layout.Add(session.Sync.Guest);
            layout.Add(session.Sync.IgnoreHost);
            layout.Add(session.Sync.HostCreatures);
            layout.Add(session.Sync.HostDeath);
            layout.Add(session.Sync.HostRoachDeath);
            layout.Add(session.Sync.HostMonsters);
            layout.Add(session.LobbyDisabled);
            layout.Add(session.PlayersDisabled);
            layout.Add(session.Unresolved);
            layout.Add(session.LastError);
            foreach (var p in session.Peers)
            {
                layout.Add(p.Id); layout.Add(p.Label); layout.Add(p.Announced); layout.Add(p.Shown);
                layout.Add(session.Sync.PetId(p.Id));
            }
            int key = layout.ToHashCode();
            if (key != lastLayout) { dirty = true; lastLayout = key; }
        }
        if (dirty || (board != null && !board.Alive))
        {
            board?.Dispose();
            board = null;
            dirty = false;
            if (open) Draw();
            else if (locker)
            {
                board = new Board(1200, 720, false);
                board.Button(L("models"), 984, 22, 183, 44, () => Open(player), true);
            }
            return;
        }
        board?.Poll();
    }

    private void Open(PlayerManager player)
    {
        local = player;
        previousLock = Cursor.lockState;
        wasVisible = Cursor.visible;
        // The locker and pause menu own their cursor. Never restore their old
        // state after the game has closed them or loaded a different player.
        ownsCursor = !locker && (!local || !local.paused);
        if (ownsCursor && local)
        {
            hadCursorPermission = local.dontAllowLockCursor;
            local.dontAllowLockCursor = true;
        }
        open = true;
        if (local)
        {
            input = new WardrobeInput(local);
            input.Block();
        }
        cameraPanel = false;
        editingPet = false;
        peerPage = 0;
        Focus(Target.Mine);
    }

    private void Close()
    {
        // Keep the click and Escape consumed through the game's Update pass.
        closing = open;
    }

    public void FinishFrame()
    {
        if (!closing || Mouse.current?.leftButton.isPressed == true) return;
        Release();
    }

    private void Release()
    {
        input?.Dispose();
        input = null;
        if (open && ownsCursor)
        {
            if (local) local.dontAllowLockCursor = hadCursorPermission;
            Cursor.lockState = previousLock;
            Cursor.visible = wasVisible;
        }
        open = closing = false;
        local = null;
        dirty = true;
    }

    private void Focus(Target next, ulong id = 0)
    {
        target = next;
        peer = id;
        selected = ActiveChoice;
        if (target == Target.Creatures) creaturePreview = (session.Sync.FollowingHost, selected);
        var choices = Options();
        page = Math.Max(0, choices.IndexOf(selected)) / PageSize;
        dirty = true;
    }

    private List<string> Options()
    {
        var choices = new List<string>();
        if (target == Target.Peer) choices.Add(null);
        if (DeathTab) choices.Add(Creature.FollowLiving);
        choices.Add("");
        choices.AddRange(session.Library.Models.Select(m => m.ModelId));
        return choices;
    }

    private void Commit()
    {
        if (target == Target.Mine)
        {
            if (editingPet) Settings.Pet = selected;
            else Settings.Mine = selected;
        }
        else if (target == Target.Default)
        {
            if (editingPet) Settings.DefaultPet = selected;
            else Settings.Default = selected;
        }
        else if (target == Target.Creatures)
        {
            if (session.Sync.FollowingHost) return;
            if (editingMonsters)
            {
                switch (monster)
                {
                    case MonsterKind.Mutant: Settings.Mutant = selected; break;
                    case MonsterKind.ForestRake: Settings.ForestRake = selected; break;
                    case MonsterKind.BabyDoll: Settings.BabyDoll = selected; break;
                }
            }
            else if (editingDeath && editingRoach) Settings.RoachDeath = selected;
            else if (editingDeath) Settings.RatDeath = selected;
            else if (editingRoach) Settings.Cockroach = selected;
            else Settings.Rat = selected;
        }
        else if (selected == null) Overrides.Remove(peer);
        else Overrides[peer] = selected;
        Save();
    }

    private void Save() { session.Changed(); dirty = true; }

    private string Name(string modelId)
    {
        if (modelId == Creature.FollowLiving) return editingRoach ? L("keepRoach") : L("keepRat");
        if (modelId == null) return L("default");
        if (modelId == "") return L("original");
        return session.Library.Find(modelId)?.Info.Name ?? L("missing") + modelId;
    }

    private void Draw()
    {
        var b = board = new Board(1112, 648, true);
        b.Box(0, 0, 1112, 648, Ink);
        b.Box(0, 0, 1112, 4, Gold);
        b.Box(0, 4, 1112, 76, Board.Panel);
        b.Box(26, 26, 8, 32, Gold);
        b.Box(38, 26, 8, 21, Gold);
        b.Box(50, 26, 8, 32, Gold);
        b.Label("SHIFT AT MIDNIGHT", 74, 10, 315, 26, 14, Gold, TextAnchor.MiddleLeft, true);
        b.Label("VRM AVATAR MOD", 73, 30, 315, 40, 25, Cream, TextAnchor.MiddleLeft, true);
        b.Label(session.Sync.Connected ? L("lobby") : L("local"),
            397, 21, 154, 40, 14, session.Sync.Connected ? Mint : Muted, TextAnchor.MiddleRight, true);
        b.Button(Settings.Share ? L("shareOn") : L("shareOff"),
            570, 22, 207, 40, () => { Settings.Share = !Settings.Share; Save(); });
        b.Button(session.Scanning ? L("scanning") : L("refresh"), 787, 22, 150, 40, session.Refresh);
        b.Button(L("close"), 947, 22, 140, 40, Close);
        b.Box(261, 96, 1, 483, Line);
        b.Box(726, 96, 1, 483, Line);
        if (cameraPanel)
        {
            DrawCamera(b);
            return;
        }
        DrawPlayers(b);
        DrawOptions(b);
        DrawDetails(b);
        b.Box(0, 597, 1112, 1, Line);
        string footer = target == Target.Mine
            ? L("sharedHint")
            : L("localHint");
        if (session.Unresolved > 0 && !editingPet)
            footer = L("unmatched");
        if (editingPet && target != Target.Mine)
            footer = L("petHint");
        if (target == Target.Creatures)
            footer = session.Sync.Guest
                ? L("ignoreHint")
                : session.Sync.Connected && Settings.Share
                    ? L("hostHint")
                    : L("creatureHint");
        bool error = session.LastError.Length > 0 || session.Library.Issues.Count > 0 ||
            session.LobbyDisabled || session.PlayersDisabled;
        if (session.PlayersDisabled)
            footer = L("bindingError");
        else if (session.LobbyDisabled)
            footer = L("syncError");
        else if (session.LastError.Length > 0) footer = L("error");
        else if (session.Library.Conflicts.Count > 0)
            footer = L("duplicate") + session.Library.Conflicts[0];
        else if (session.Library.Issues.Count > 0) footer = L("fileError");
        // A long ID can be truncated in a list row. Keep the entire key readable here.
        string inspected = target == Target.Peer ? Announcement :
            target == Target.Creatures && session.Sync.FollowingHost ? ActiveChoice : selected;
        bool fullId = !error && inspected is { Length: > 0 } && inspected != Creature.FollowLiving;
        b.Label(footer, 25, fullId ? 598 : 605, 875, fullId ? 24 : 34, 15, error ? Red : Muted);
        if (fullId)
            b.Label((target == Target.Peer ? L("peerId") : L("modelId")) +
                inspected, 25, 621, 1058, 22, 12, Mint);
        b.Label(L("files") + session.Library.Models.Count, 906, 605, 180, 34, 14, Muted, TextAnchor.MiddleRight, true);
    }

    private void DrawCamera(Board b)
    {
        var settings = Settings.Camera;
        b.Label(L("camera"), 32, 105, 210, 40, 21, Cream, TextAnchor.MiddleLeft, true);
        b.Label(L("expressions"), 32, 246, 210, 40, 20, Cream, TextAnchor.MiddleLeft, true);
        b.Button(Settings.AutoBlink ? L("blinkOn") : L("blinkOff"),
            20, 292, 220, 44, () => { Settings.AutoBlink = !Settings.AutoBlink; Save(); }, Settings.AutoBlink);
        b.Button(Settings.LipSync ? L("lipsOn") : L("lipsOff"),
            20, 347, 220, 44, () => { Settings.LipSync = !Settings.LipSync; Save(); }, Settings.LipSync);
        b.Button(L("back"), 20, 159, 220, 46, () => { cameraPanel = false; dirty = true; });
        b.Label(L("view"), 290, 104, 400, 36, 20, Cream, TextAnchor.MiddleLeft, true);
        void Mode(int i, ViewMode mode, string name) =>
            b.Button(name, 290 + i * 138, 151, 128, 46, () => { settings.Mode = mode; Save(); }, settings.Mode == mode);
        Mode(0, ViewMode.First, L("first"));
        Mode(1, ViewMode.Rear, L("rear"));
        Mode(2, ViewMode.Front, L("front"));
        void Adjust(int y, string label, float value, float step, Action<float> set)
        {
            b.Label(label, 290, y, 183, 42, 17, Cream);
            b.Button("−", 476, y, 42, 42, () => { set(value - step); Save(); });
            b.Label($"{value:0.0} m", 518, y, 134, 42, 18, Mint, TextAnchor.MiddleCenter);
            b.Button("+", 652, y, 42, 42, () => { set(value + step); Save(); });
        }
        Adjust(234, L("distance"), settings.Distance, .2f, v => settings.Distance = v);
        Adjust(296, L("horizontal"), settings.Shoulder, .1f, v => settings.Shoulder = v);
        Adjust(358, L("height"), settings.Height, .1f, v => settings.Height = v);
        b.Button(settings.Remember ? L("rememberOn") : L("rememberOff"),
            290, 446, 404, 46, () => { settings.Remember = !settings.Remember; Save(); }, settings.Remember);
        b.Button(L("reset"), 290, 511, 404, 46, () => { settings.Reset(); Save(); });
        b.Label(L("controls"), 754, 108, 330, 36, 16, Gold, TextAnchor.MiddleLeft, true);
        b.Label(L("instructions"),
            754, 163, 316, 370, 17, Cream, TextAnchor.UpperLeft, false, true);
        b.Label(L("cameraHint"),
            28, 596, 1040, 36, 16, Muted);
    }

    private void DrawPlayers(Board b)
    {
        void Row(float y, string title, string value, Target which, ulong id = 0)
        {
            bool focus = which == target && id == peer;
            b.Hit(18, y, 226, 60, () => Focus(which, id), focus ? Active : Board.Panel, Hover);
            if (focus) b.Box(18, y, 4, 60, Gold);
            b.Label(title, 33, y + 4, 198, 27, 17, Cream, TextAnchor.MiddleLeft, true);
            b.Label(value, 33, y + 29, 198, 25, 14, focus ? Mint : Muted);
        }
        Row(110, L("me"), Name(editingPet ? Settings.Pet : Settings.Mine), Target.Mine);
        b.Button(L("camera"), 18, 552, 226, 35, () => { cameraPanel = true; dirty = true; });
        Row(186, L("fallback"), Name(GlobalChoice), Target.Default);
        void Creatures(bool monsters)
        {
            editingMonsters = monsters;
            editingDeath = editingRoach = false;
            Focus(Target.Creatures);
        }
        b.Button(L("pests"), 18, 260, 110, 38, () => Creatures(false), target == Target.Creatures && !editingMonsters);
        b.Button(L("monsters"), 132, 260, 112, 38, () => Creatures(true), target == Target.Creatures && editingMonsters);
        var players = session.Peers;
        int pages = Math.Max(1, (players.Count + 2) / 3);
        peerPage = Math.Min(peerPage, pages - 1);
        b.Label(L("teammates") + "   " + players.Count, 24, 312, 148, 32, 14, Muted, TextAnchor.MiddleLeft, true);
        if (pages > 1)
        {
            b.Button("<", 174, 314, 31, 28, () => { peerPage = (peerPage + pages - 1) % pages; dirty = true; });
            b.Button(">", 211, 314, 31, 28, () => { peerPage = (peerPage + 1) % pages; dirty = true; });
        }
        int i = 0;
        foreach (var p in players.Skip(peerPage * 3).Take(3))
        {
            bool Available(string id) => session.Library.Has(id) && !session.Failed.Contains(id);
            string announced = editingPet ? session.Sync.PetId(p.Id) : p.Announced;
            bool missing = announced != "" && !Available(announced);
            string shown = editingPet ? announced == "" ? "" : Settings.ResolvePet(p.Id, announced, Available) : p.Shown;
            Row(351 + i++ * 68, string.IsNullOrWhiteSpace(p.Label) ? p.Id.ToString() : p.Label,
                (missing ? L("fallbackPrefix") : "") + Name(shown), Target.Peer, p.Id);
        }
        if (players.Count == 0) b.Label(L("teamHint"),
            25, 351, 204, 100, 16, Muted, TextAnchor.UpperLeft, false, true);
    }

    private void DrawOptions(Board b)
    {
        var list = Options();
        int pages = (list.Count + PageSize - 1) / PageSize;
        page = Math.Clamp(page, 0, pages - 1);
        if (!list.Contains(selected)) selected = "";
        bool creatures = target == Target.Creatures;
        void Tab(bool right, bool death = false)
        {
            if (creatures) { editingRoach = right; editingDeath = death; }
            else editingPet = right;
            Focus(target, peer);
        }
        if (creatures && editingMonsters)
        {
            void MonsterTab(string label, MonsterKind kind, int x, int width) =>
                b.Button(label, x, 94, width, 38, () => { monster = kind; Focus(target); }, monster == kind);
            MonsterTab(L("mutant"), MonsterKind.Mutant, 283, 126);
            MonsterTab(L("forestRake"), MonsterKind.ForestRake, 413, 129);
            MonsterTab(L("babyDoll"), MonsterKind.BabyDoll, 546, 158);
        }
        else if (creatures)
        {
            b.Button(L("rat"), 283, 94, 78, 38, () => Tab(false), !editingRoach && !editingDeath);
            b.Button(L("ratDeath"), 365, 94, 101, 38, () => Tab(false, true), !editingRoach && editingDeath);
            b.Button(L("roach"), 470, 94, 102, 38, () => Tab(true), editingRoach && !editingDeath);
            b.Button(L("roachDeath"), 576, 94, 128, 38, () => Tab(true, true), editingRoach && editingDeath);
        }
        else
        {
            b.Button(L("player"), 283, 94, 206, 38, () => Tab(false), !editingPet);
            b.Button(L("pet"), 498, 94, 206, 38, () => Tab(true), editingPet);
        }
        string subtitle = target == Target.Peer ? CurrentPeer.Label + "   /   " + Name(Announcement) :
            L("current") + Name(ActiveChoice);
        if (creatures && session.Sync.Guest)
        {
            if (session.Sync.FollowingHost)
            {
                var host = editingMonsters ? session.Sync.HostMonsters.For(monster) : editingDeath ? (editingRoach ? session.Sync.HostRoachDeath : session.Sync.HostDeath) : editingRoach ? session.Sync.HostCreatures.Cockroach : session.Sync.HostCreatures.Rat;
                subtitle = (host == ActiveChoice ? L("host") : L("fallbackPrefix")) + Name(ActiveChoice);
            }
            b.Label(subtitle, 286, 134, 220, 34, 15, Muted);
            b.Button(session.Sync.IgnoreHost ? L("ignoreOn") :
                L("ignoreOff"), 510, 136, 194, 32, () =>
                {
                    session.Sync.ToggleIgnoreHost();
                    Focus(Target.Creatures);
                }, session.Sync.IgnoreHost);
        }
        else b.Label(subtitle, 286, 134, 416, 28, 15, Muted);
        for (int k = 0; k < PageSize && page * PageSize + k < list.Count; k++)
        {
            var key = list[page * PageSize + k];
            var item = session.Library.Find(key);
            int y = 174 + k * 72;
            bool chosen = selected == key;
            b.Hit(283, y, 421, 64, () => { selected = key; dirty = true; }, chosen ? Active : Board.Panel, Hover);
            if (chosen) b.Box(283, y, 4, 64, Gold);
            b.Portrait(item, 295, y + 8, 48, key == null ? "=" : item == null ? "G" : "#");
            b.Label(Name(key), 357, y + 5, 240, 29, 18, Cream, TextAnchor.MiddleLeft, true);
            b.Label(key == Creature.FollowLiving ? Name(editingRoach ? session.DisplayedCreatures.Cockroach : session.DisplayedCreatures.Rat) : item == null ? (key == null ? Name(GlobalChoice) : "Shift At Midnight") :
                key, 357, y + 33, 248, 24, 14, Muted);
            if (key == ActiveChoice) b.Label(L("active"), 606, y + 14, 84, 36, 14, Mint, TextAnchor.MiddleRight, true);
        }
        if (session.Library.Models.Count == 0 && !session.Scanning)
            b.Label(L("folder", ModInfo.ModelFolder),
                289, 337, 397, 100, 17, Muted, TextAnchor.UpperLeft, false, true);
        if (pages > 1)
        {
            void Step(int by) { page = (page + by + pages) % pages; selected = list[page * PageSize]; dirty = true; }
            b.Button("<", 284, 537, 54, 36, () => Step(-1));
            b.Label($"{page + 1}  /  {pages}", 341, 537, 302, 36, 16, Muted, TextAnchor.MiddleCenter);
            b.Button(">", 650, 537, 54, 36, () => Step(1));
        }
    }

    private void DrawDetails(Board b)
    {
        var item = session.Library.Find(selected);
        b.Portrait(item, 780, 101, 280, selected == null ? "=" : item == null ? "G" : "#");
        b.Label(Name(selected), 754, 389, 332, 37, 22, Cream, TextAnchor.MiddleLeft, true);
        string byline = selected == Creature.FollowLiving ? Name(editingRoach ? session.DisplayedCreatures.Cockroach : session.DisplayedCreatures.Rat) : item == null ? selected == null ? Name(GlobalChoice) : "Shift At Midnight" :
            string.Join("   /   ", new[] { item.Info.Author, item.Info.Version }.Where(x => x.Length > 0));
        b.Label(byline, 754, 424, 330, 27, 15, Mint);
        if (item != null)
        {
            b.Label(item.Info.Triangles.ToString("N0") + L("triangles") + item.Info.Draws + L("sections"),
                754, 450, 330, 26, 15, Muted);
            b.Label(item.Info.Description, 754, 479, 330, 46, 15, Muted, TextAnchor.UpperLeft, false, true);
        }
        else b.Label(selected == Creature.FollowLiving ? (editingRoach ? L("keepRoachHint") : L("keepRatHint")) : selected == null ? L("peerHint") :
            L("originalHint"), 754, 459, 325, 63, 16, Muted, TextAnchor.UpperLeft, false, true);
        if (target == Target.Creatures && session.Sync.FollowingHost)
        {
            b.Box(753, 532, 333, 47, Tile);
            b.Label(L("following"), 753, 532, 333, 47, 17, Mint, TextAnchor.MiddleCenter, true);
        }
        else if (selected != null && session.Failed.Contains(selected))
            b.Label(L("failed"), 755, 532, 328, 47, 16, Red, TextAnchor.MiddleCenter, true);
        else if (selected == ActiveChoice)
        {
            b.Box(753, 532, 333, 47, Tile);
            b.Label(L("selected"), 753, 532, 333, 47, 17, Mint, TextAnchor.MiddleCenter, true);
        }
        else b.Button(target switch
            {
                Target.Mine when editingPet => L("usePet"),
                Target.Mine => L("wear"),
                Target.Creatures when session.Sync.Connected && !session.Sync.Guest && Settings.Share =>
                    L("applyLobby"),
                Target.Creatures => L("applyLocal"),
                _ => L("setFallback")
            },
            753, 532, 333, 47, Commit, true);
    }

    public void Dispose()
    {
        Release();
        board?.Dispose();
        board = null;
    }
}
