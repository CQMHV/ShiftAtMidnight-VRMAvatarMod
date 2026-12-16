// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using UnityEngine.InputSystem;
using static ShiftAtMidnight.VRMAvatarMod.UI.Board;

namespace ShiftAtMidnight.VRMAvatarMod.UI;

internal sealed class Wardrobe(Session session) : IDisposable
{
    private enum Target { Mine, Default, Peer, Creatures }
    private bool editingRoach;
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
    public bool IsOpen => open;
    private CursorLockMode previousLock;
    private PlayerManager local;
    private int lastLayout;
    private Catalog visibleCatalog;
    private Selections Settings => session.Prefs;
    private bool Zh => Settings.Language == "zh";
    private string L(string english, string chinese) => Zh ? chinese : english;
    private Peer CurrentPeer => session.Peers.FirstOrDefault(p => p.Id == peer);
    private string ActiveChoice => target switch
    {
        Target.Mine => editingPet ? Settings.Pet : Settings.Mine,
        Target.Creatures when session.Sync.FollowingHost =>
            editingRoach ? session.DisplayedCreatures.Cockroach : session.DisplayedCreatures.Rat,
        Target.Creatures => editingRoach ? Settings.Cockroach : Settings.Rat,
        Target.Default => GlobalChoice,
        _ => Overrides.TryGetValue(peer, out var id) ? id : null
    };

    public void Update()
    {
        var client = ClientPlayer.Instance;
        var player = client ? client.playerMan : null;
        bool nowLocker = player && player.customizablesMenuOpen;
        if (open && ((locker && !nowLocker) || local != player)) Close();
        if (nowLocker != locker) { locker = nowLocker; dirty = true; }
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f8Key.wasPressedThisFrame)
        {
            if (open) Close(); else Open(player);
        }
        else if (open && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) Close();

        if (open)
        {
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
                board.Button(L("F8   MODELS", "F8   角色模型"), 984, 22, 183, 44, () => Open(player), true);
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
        cameraPanel = false;
        editingPet = false;
        peerPage = 0;
        Focus(Target.Mine);
    }

    private void Close()
    {
        if (open && ownsCursor)
        {
            if (local) local.dontAllowLockCursor = hadCursorPermission;
            Cursor.lockState = previousLock;
            Cursor.visible = wasVisible;
        }
        open = false;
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
            if (editingRoach) Settings.Cockroach = selected;
            else Settings.Rat = selected;
        }
        else if (selected == null) Overrides.Remove(peer);
        else Overrides[peer] = selected;
        Save();
    }

    private void Save() { session.Changed(); dirty = true; }

    private string Name(string modelId)
    {
        if (modelId == null) return L("Use default", "跟随全局");
        if (modelId == "") return L("Game original", "游戏原版");
        return session.Library.Find(modelId)?.Info.Name ?? L("Missing ", "本地缺少 ") + modelId;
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
        b.Label(session.Sync.Connected ? L("STEAM LOBBY", "Steam 大厅已连接") : L("LOCAL", "本地模式"),
            397, 21, 154, 40, 14, session.Sync.Connected ? Mint : Muted, TextAnchor.MiddleRight, true);
        b.Button(Settings.Share ? L("Share ID   ON", "同步标识   开") : L("Share ID   OFF", "同步标识   关"),
            570, 22, 156, 40, () => { Settings.Share = !Settings.Share; Save(); });
        b.Button(Zh ? "English" : "中文", 736, 22, 92, 40, () => { Settings.Language = Zh ? "en" : "zh"; Save(); });
        b.Button(session.Scanning ? L("Scanning", "扫描中") : L("Refresh", "重新扫描"), 838, 22, 115, 40, session.Refresh);
        b.Button(L("Close  F8", "关闭  F8"), 963, 22, 124, 40, Close);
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
            ? L("Shares player and pet IDs for this match and their model IDs. No names or files.",
                "仅同步本局玩家与宠物编号及模型 ID，不发送宠物名和模型文件。")
            : L("Local only. A matching model always takes priority over your fallback.",
                "仅对你生效。若本地存在队友正在使用的模型，优先显示该模型。");
        if (session.Unresolved > 0 && !editingPet)
            footer = L("Unmatched players use the global fallback, then the game original. Check mod versions and sharing.",
                "未匹配的队友先用全局回退，再用原版。请确认双方版本一致并开启同步。");
        if (editingPet && target != Target.Mine)
            footer = L("Missing pet models use the owner's override, then the pet default, then the original.",
                "缺少宠物模型时，依次使用该玩家的宠物回退、全局宠物回退和游戏原版。");
        if (target == Target.Creatures)
            footer = session.Sync.Guest
                ? L("Ignore host applies to both species in this lobby only. Leave to reset it.",
                    "屏蔽房主后，老鼠和蟑螂都使用自己的设置。退出房间后自动关闭屏蔽。")
                : session.Sync.Connected && Settings.Share
                    ? L("As host, you share rat and cockroach model IDs with the lobby.",
                        "你是房主，老鼠和蟑螂的模型 ID 会同步给队友。")
                    : L("Local appearance only. Choose lightweight models for large groups.",
                        "当前仅自己可见。数量较多时建议选择轻量模型。");
        bool error = session.LastError.Length > 0 || session.Library.Issues.Count > 0 ||
            session.LobbyDisabled || session.PlayersDisabled;
        if (session.PlayersDisabled)
            footer = L("Player binding unavailable. Check BepInEx/LogOutput.log before restarting.",
                "角色绑定不可用。请在重启前查看 BepInEx/LogOutput.log。");
        else if (session.LobbyDisabled)
            footer = L("Lobby sync unavailable. Local models still work. Check BepInEx/LogOutput.log.",
                "大厅同步不可用，仍可使用本地模型。请查看 BepInEx/LogOutput.log。");
        else if (session.LastError.Length > 0) footer = session.LastError;
        else if (session.Library.Conflicts.Count > 0)
            footer = L("Duplicate ID · Keep one file and refresh · ", "ID 冲突，请只保留一份文件后重新扫描 · ") + session.Library.Conflicts[0];
        else if (session.Library.Issues.Count > 0) footer = session.Library.Issues[0];
        // A long ID can be truncated in a list row. Keep the entire key readable here.
        string inspected = target == Target.Peer ? Announcement :
            target == Target.Creatures && session.Sync.FollowingHost ? ActiveChoice : selected;
        bool fullId = !error && inspected is { Length: > 0 };
        b.Label(footer, 25, fullId ? 598 : 605, 875, fullId ? 24 : 34, 15, error ? Red : Muted);
        if (fullId)
            b.Label((target == Target.Peer ? L("Peer model ID   ", "队友模型 ID   ") : L("Model ID   ", "模型 ID   ")) +
                inspected, 25, 621, 1058, 22, 12, Mint);
        b.Label(L("LOCAL FILES   ", "本地文件   ") + session.Library.Models.Count, 906, 605, 180, 34, 14, Muted, TextAnchor.MiddleRight, true);
    }

    private void DrawCamera(Board b)
    {
        var settings = Settings.Camera;
        b.Label(L("Camera & face", "视角与表情"), 32, 105, 210, 40, 21, Cream, TextAnchor.MiddleLeft, true);
        b.Label(L("Expressions", "表情设置"), 32, 246, 210, 40, 20, Cream, TextAnchor.MiddleLeft, true);
        b.Button(Settings.AutoBlink ? L("Auto blink   ON", "自动眨眼   开") : L("Auto blink   OFF", "自动眨眼   关"),
            20, 292, 220, 44, () => { Settings.AutoBlink = !Settings.AutoBlink; Save(); }, Settings.AutoBlink);
        b.Button(Settings.LipSync ? L("Lip sync   ON", "语音口型   开") : L("Lip sync   OFF", "语音口型   关"),
            20, 347, 220, 44, () => { Settings.LipSync = !Settings.LipSync; Save(); }, Settings.LipSync);
        b.Button(L("Back to models", "返回模型选择"), 20, 159, 220, 46, () => { cameraPanel = false; dirty = true; });
        b.Label(L("View mode", "视角模式"), 290, 104, 400, 36, 20, Cream, TextAnchor.MiddleLeft, true);
        void Mode(int i, ViewMode mode, string name) =>
            b.Button(name, 290 + i * 138, 151, 128, 46, () => { settings.Mode = mode; Save(); }, settings.Mode == mode);
        Mode(0, ViewMode.First, L("First person", "第一人称"));
        Mode(1, ViewMode.Rear, L("Behind", "第三人称背面"));
        Mode(2, ViewMode.Front, L("Front", "第三人称正面"));
        void Adjust(int y, string label, float value, float step, Action<float> set)
        {
            b.Label(label, 290, y, 183, 42, 17, Cream);
            b.Button("−", 476, y, 42, 42, () => { set(value - step); Save(); });
            b.Label($"{value:0.0} m", 518, y, 134, 42, 18, Mint, TextAnchor.MiddleCenter);
            b.Button("+", 652, y, 42, 42, () => { set(value + step); Save(); });
        }
        Adjust(234, L("Distance", "镜头距离"), settings.Distance, .2f, v => settings.Distance = v);
        Adjust(296, L("Left / right", "左右偏移"), settings.Shoulder, .1f, v => settings.Shoulder = v);
        Adjust(358, L("Height", "高度偏移"), settings.Height, .1f, v => settings.Height = v);
        b.Button(settings.Remember ? L("Remember view   ON", "记住视角   开") : L("Remember view   OFF", "记住视角   关"),
            290, 446, 404, 46, () => { settings.Remember = !settings.Remember; Save(); }, settings.Remember);
        b.Button(L("Reset camera position", "重置镜头位置"), 290, 511, 404, 46, () => { settings.Reset(); Save(); });
        b.Label(L("WHILE PLAYING", "操作说明"), 754, 108, 330, 36, 16, Gold, TextAnchor.MiddleLeft, true);
        b.Label(L("F5   Cycle views\n\nWheel   Zoom\n\nHold Alt and move the mouse to look around. Release to return.\n\nThe game controls the camera during special interactions and spectating.",
            "F5   切换视角\n\n滚轮   调整距离\n\n按住 Alt 并移动鼠标可环视，松开后回到跟随视角。\n\n特殊交互及观战时由游戏控制镜头。"),
            754, 163, 316, 370, 17, Cream, TextAnchor.UpperLeft, false, true);
        b.Label(L("Camera changes are local. Close F8 to play.", "视角仅对自己生效。关闭 F8 后继续游戏。"),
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
        Row(110, L("Me", "我"), Name(editingPet ? Settings.Pet : Settings.Mine), Target.Mine);
        b.Button(L("Camera & face", "视角与表情"), 18, 552, 226, 35, () => { cameraPanel = true; dirty = true; });
        Row(186, L("Default fallback", "全局回退"), Name(GlobalChoice), Target.Default);
        b.Button(L("Rats & cockroaches", "老鼠与蟑螂"), 18, 260, 226, 38,
            () => Focus(Target.Creatures), target == Target.Creatures);
        var players = session.Peers;
        int pages = Math.Max(1, (players.Count + 2) / 3);
        peerPage = Math.Min(peerPage, pages - 1);
        b.Label(L("TEAMMATES", "队友") + "   " + players.Count, 24, 312, 148, 32, 14, Muted, TextAnchor.MiddleLeft, true);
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
                (missing ? L("Fallback · ", "回退 · ") : "") + Name(shown), Target.Peer, p.Id);
        }
        if (players.Count == 0) b.Label(L("Teammates appear here during a shift.", "进入联机班次后，可在此为每位队友指定回退模型。"),
            25, 351, 204, 100, 16, Muted, TextAnchor.UpperLeft, false, true);
    }

    private void DrawOptions(Board b)
    {
        var list = Options();
        int pages = (list.Count + PageSize - 1) / PageSize;
        page = Math.Clamp(page, 0, pages - 1);
        if (!list.Contains(selected)) selected = "";
        bool creatures = target == Target.Creatures;
        bool second = creatures ? editingRoach : editingPet;
        void Tab(bool right)
        {
            if (creatures) editingRoach = right;
            else editingPet = right;
            Focus(target, peer);
        }
        b.Button(creatures ? L("Rat", "老鼠") : L("Player model", "玩家模型"), 283, 94, 206, 38, () => Tab(false), !second);
        b.Button(creatures ? L("Cockroach", "蟑螂") : L("Pet model", "宠物模型"), 498, 94, 206, 38, () => Tab(true), second);
        string subtitle = target == Target.Peer ? CurrentPeer.Label + "   /   " + Name(Announcement) :
            L("Current · ", "已选择 · ") + Name(ActiveChoice);
        if (creatures && session.Sync.Guest)
        {
            if (session.Sync.FollowingHost)
            {
                var host = editingRoach ? session.Sync.HostCreatures.Cockroach : session.Sync.HostCreatures.Rat;
                subtitle = (host == ActiveChoice ? L("Host · ", "房主 · ") : L("Fallback · ", "回退 · ")) + Name(ActiveChoice);
            }
            b.Label(subtitle, 286, 134, 220, 34, 15, Muted);
            b.Button(session.Sync.IgnoreHost ? L("Ignore host  ON", "屏蔽房主设置  开") :
                L("Ignore host  OFF", "屏蔽房主设置  关"), 510, 136, 194, 32, () =>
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
            b.Label(item == null ? (key == null ? Name(GlobalChoice) : "Shift At Midnight") :
                key, 357, y + 33, 248, 24, 14, Muted);
            if (key == ActiveChoice) b.Label(L("IN USE", "已选"), 606, y + 14, 84, 36, 14, Mint, TextAnchor.MiddleRight, true);
        }
        if (session.Library.Models.Count == 0 && !session.Scanning)
            b.Label(L($"Put .vrm files in the game folder under\n{ModInfo.ModelFolder}\nThen press Refresh.",
                $"在游戏目录下的以下文件夹放入 .vrm 文件\n{ModInfo.ModelFolder}\n然后点击“重新扫描”。"),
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
        string byline = item == null ? selected == null ? Name(GlobalChoice) : "Shift At Midnight" :
            string.Join("   /   ", new[] { item.Info.Author, item.Info.Version }.Where(x => x.Length > 0));
        b.Label(byline, 754, 424, 330, 27, 15, Mint);
        if (item != null)
        {
            b.Label(item.Info.Triangles.ToString("N0") + L(" tris   ·   ", " 三角面   ·   ") + item.Info.Draws + L(" sections", " 子网格"),
                754, 450, 330, 26, 15, Muted);
            b.Label(item.Info.Description, 754, 479, 330, 46, 15, Muted, TextAnchor.UpperLeft, false, true);
        }
        else b.Label(selected == null ? L("Follow your default if this teammate's model is missing.",
            "缺少这位队友的模型时，跟随你的全局回退设置。") :
            L("Use the original in-game character.", "显示游戏自带的角色外观。"), 754, 459, 325, 63, 16, Muted, TextAnchor.UpperLeft, false, true);
        if (target == Target.Creatures && session.Sync.FollowingHost)
        {
            b.Box(753, 532, 333, 47, Tile);
            b.Label(L("Following host", "跟随房主设置"), 753, 532, 333, 47, 17, Mint, TextAnchor.MiddleCenter, true);
        }
        else if (selected != null && session.Failed.Contains(selected))
            b.Label(L("Load failed · refresh to retry", "加载失败，请重新扫描"), 755, 532, 328, 47, 16, Red, TextAnchor.MiddleCenter, true);
        else if (selected == ActiveChoice)
        {
            b.Box(753, 532, 333, 47, Tile);
            b.Label(L("Selected", "已选择"), 753, 532, 333, 47, 17, Mint, TextAnchor.MiddleCenter, true);
        }
        else b.Button(target switch
            {
                Target.Mine when editingPet => L("Use for pets", "设为宠物模型"),
                Target.Mine => L("Wear this model", "使用这个模型"),
                Target.Creatures when session.Sync.Connected && !session.Sync.Guest && Settings.Share =>
                    L("Apply to lobby", "应用到房间"),
                Target.Creatures => L("Apply locally", "应用到本机"),
                _ => L("Set fallback", "设为回退选项")
            },
            753, 532, 333, 47, Commit, true);
    }

    public void Dispose()
    {
        Close();
        board?.Dispose();
        board = null;
    }
}
