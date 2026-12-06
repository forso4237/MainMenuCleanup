using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Main.EventPanel;
using UnityEngine;
using UnityEngine.UI;

namespace MainMenuCleanup.UI;

/// <summary>
/// Moves main menu buttons to fill the gaps left by removed ones. Every move is re-checked each frame and is
/// idempotent: positions are worked out from where things were before this mod touched them, so screen size
/// changes and the game's own aspect ratio adjustments are followed instead of fought. Turning the setting off
/// puts everything back.
/// </summary>
internal static class MenuLayout
{
    private const float Epsilon = 0.01f;

    /// <summary>A transform this mod may move, with where it started.</summary>
    private sealed class Moved
    {
        public Transform root;
        public Vector3 originalLocal;
    }

    /// <summary>A button in a row or column: its root (what gets moved) and visual (what gets measured).</summary>
    private sealed class Slot
    {
        public RectTransform visual;
        public Moved moved;
        public List<Moved> attached = [];
        public bool isMonkeys;
        public bool isKnowledge;
        public bool isMods;
        public bool isPlay;
        public Vector2 natural;
    }

    private static MainMenu menu;
    private static readonly List<Slot> BottomRow = [];
    private static readonly List<Slot> LeftColumn = [];
    private static Transform avatar;
    private static Transform playerName, xpBar, levelStar;
    private static float columnLeft, columnRight;
    private static Vector2 columnButtonSize;
    private static readonly List<Moved> PlayerInfoParts = [];

    internal static void Reset()
    {
        Restore();
        menu = null;
        BottomRow.Clear();
        LeftColumn.Clear();
        avatar = null;
        playerName = xpBar = levelStar = null;
        PlayerInfoParts.Clear();
    }

    internal static void Update(MainMenu mainMenu)
    {
        if (mainMenu == null) return;
        if (menu == null || menu.Pointer != mainMenu.Pointer)
        {
            Reset();
            menu = mainMenu;
            CollectBottomRow();
            CollectLeftColumn();
            CollectPlayerInfo();
        }

        if (!menu.gameObject.activeInHierarchy) return;

        if (!MainMenuCleanup.ReorganizeButtons)
        {
            Restore();
            return;
        }

        SpaceBottomRow();
        ShiftPlayerInfo();
        StackLeftColumn();
    }

    #region Collecting

    private static void CollectBottomRow()
    {
        // Every bottom-row button, hidden ones included: hidden ones still mark where the row starts and ends.
        var visuals = new List<Component>
        {
            menu.monkeysBtn, menu.heroesBtn, menu.legendsBtn, menu.playBtn,
            menu.coopBtn, menu.powersBtn, menu.knowledgeBtn
        };
        var mods = menu.transform.Find("BottomButtonGroup/Mods");
        var modsButton = mods == null ? null : mods.GetComponentInChildren<Button>(true);
        if (modsButton != null) visuals.Add(modsButton);

        var tracked = visuals.Where(v => v != null).Select(v => v.transform).ToList();
        foreach (var visual in tracked)
        {
            var rect = visual.TryCast<RectTransform>();
            if (rect == null) continue;
            BottomRow.Add(new Slot
            {
                visual = rect,
                moved = Track(OwnRoot(visual, tracked)),
                isMonkeys = Same(visual, menu.monkeysBtn),
                isKnowledge = Same(visual, menu.knowledgeBtn),
                isMods = Same(visual, modsButton),
                isPlay = Same(visual, menu.playBtn)
            });
        }
    }

    /// <summary>
    /// The column of round buttons down the left side: Settings, Achievements, Store (with Load Game in the same
    /// spot) and Trophy Store, plus anything else lined up with them between the top and bottom ones. The
    /// player info above it and the exit button in the corner below are left alone.
    /// </summary>
    private static void CollectLeftColumn()
    {
        var named = new Component[] {menu.settingsBtn, menu.achievementsBtn, menu.storeBtn, menu.trophyStoreBtn}
            .Where(c => c != null)
            .Select(c => c.transform.Cast<RectTransform>())
            .ToList();
        if (named.Count == 0) return;

        var size = WorldSize(named[0]);
        var columnX = named.Average(r => Center(r).x);
        columnButtonSize = size;
        columnLeft = columnX - size.x / 2;
        columnRight = columnX + size.x / 2;
        var top = named.Max(r => Center(r).y) + size.y * 0.5f;
        var bottom = named.Min(r => Center(r).y) - size.y * 0.5f;

        // Every button in the menu except the bottom row, the event sidebar, the player info and the exit button.
        var bottomGroup = menu.transform.Find("BottomButtonGroup");
        var playerInfo = menu.transform.Find("PlayerInfo");
        var eventPanel = menu.GetComponentInChildren<MainMenuEventPanel>(true);
        var exit = menu.exitBtn == null ? null : menu.exitBtn.transform;
        var buttons = menu.GetComponentsInChildren<Selectable>(true)
            .Where(s => bottomGroup == null || !s.transform.IsChildOf(bottomGroup))
            .Where(s => playerInfo == null || !s.transform.IsChildOf(playerInfo))
            .Where(s => eventPanel == null || !s.transform.IsChildOf(eventPanel.transform))
            .Where(s => exit == null || (!s.transform.IsChildOf(exit) && !exit.IsChildOf(s.transform)))
            .Select(s => s.transform)
            .ToList();

        var seen = new HashSet<System.IntPtr>();
        foreach (var button in buttons)
        {
            var rect = button.TryCast<RectTransform>();
            if (rect == null) continue;

            var root = OwnRoot(button, buttons);
            if (!seen.Add(root.Pointer)) continue;

            var center = Center(rect);
            var isNamed = named.Any(r => r.Pointer == rect.Pointer);
            var inLine = Mathf.Abs(center.x - columnX) < size.x * 0.75f && center.y <= top && center.y >= bottom;
            if (!inLine && !isNamed) continue;

            LeftColumn.Add(new Slot
            {
                visual = rect,
                moved = Track(root),
                attached = MenuCleaner.AttachmentsOf(menu, root).Select(a => Track(a.transform)).ToList()
            });
        }
    }

    /// <summary>
    /// The top-left player info: your avatar, and everything beside it (level, XP bar, name, mailbox), as the
    /// pieces directly under PlayerInfo.
    /// </summary>
    private static void CollectPlayerInfo()
    {
        var playerInfo = menu.transform.Find("PlayerInfo");
        if (playerInfo == null) return;
        avatar = playerInfo.Find("PlayerAvatar");
        if (avatar == null) return;
        playerName = playerInfo.Find("Name");
        xpBar = playerInfo.Find("XpBar");
        levelStar = playerInfo.Find("LvlStar");

        for (var i = 0; i < playerInfo.childCount; i++)
        {
            var child = playerInfo.GetChild(i);
            if (child.Pointer != avatar.Pointer) PlayerInfoParts.Add(Track(child));
        }
    }

    /// <summary>
    /// The highest ancestor of <paramref name="visual"/> that holds no other tracked button, so moving it never
    /// drags a second button along (Play and Legends may share a parent).
    /// </summary>
    private static Transform OwnRoot(Transform visual, List<Transform> tracked)
    {
        var current = visual;
        while (current.parent != null && current.parent != menu.transform)
        {
            var parent = current.parent;
            if (parent.name == "BottomButtonGroup") break;
            if (tracked.Any(other => other.Pointer != visual.Pointer && other.IsChildOf(parent))) break;
            current = parent;
        }
        return current;
    }

    private static bool Same(Transform a, Component b) => b != null && a.Pointer == b.transform.Pointer;

    private static Moved Track(Transform root) => new() {root = root, originalLocal = root.localPosition};

    #endregion

    #region Geometry

    /// <summary>Where the root would be in world space if this mod had never moved it.</summary>
    private static Vector3 NaturalWorld(Moved moved) =>
        moved.root.parent == null ? moved.originalLocal : moved.root.parent.TransformPoint(moved.originalLocal);

    private static Vector2 Center(RectTransform rect) => rect.TransformPoint(rect.rect.center);

    private static Vector2 WorldSize(RectTransform rect)
    {
        var min = rect.TransformPoint(rect.rect.min);
        var max = rect.TransformPoint(rect.rect.max);
        return new Vector2(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y));
    }

    /// <summary>Works out where each slot's visual would be if this mod hadn't moved anything.</summary>
    private static void MeasureNatural(IEnumerable<Slot> slots)
    {
        foreach (var slot in slots)
        {
            var shift = slot.moved.root.position - NaturalWorld(slot.moved);
            slot.natural = Center(slot.visual) - (Vector2) shift;
        }
    }

    private static void MoveVisualTo(Slot slot, float? x, float? y)
    {
        var center = Center(slot.visual);
        var delta = new Vector3(x.HasValue ? x.Value - center.x : 0, y.HasValue ? y.Value - center.y : 0, 0);
        if (delta.sqrMagnitude <= Epsilon * Epsilon) return;
        slot.moved.root.position += delta;

        // Badges drawn on the button but kept elsewhere in the menu go where it goes.
        foreach (var attached in slot.attached)
        {
            if (attached.root != null) attached.root.position += delta;
        }
    }

    #endregion

    #region Layout

    /// <summary>
    /// Keeps the gap between bottom buttons at what it is with Monkeys and Monkey Knowledge removed (the six
    /// that are left then fill the row from Monkeys' old spot to Knowledge's). Fewer buttons keep that gap and
    /// gather around the middle instead of spreading out; more buttons squeeze to fit the full row. Mods is
    /// always last.
    /// </summary>
    private static void SpaceBottomRow()
    {
        var slots = BottomRow.Where(s => s.visual != null && s.moved.root != null).ToList();
        if (slots.Count < 2) return;
        MeasureNatural(slots);

        var fullLeft = slots.Min(s => s.natural.x);
        var fullRight = slots.Max(s => s.natural.x);
        var monkeys = slots.FirstOrDefault(s => s.isMonkeys);
        var knowledge = slots.FirstOrDefault(s => s.isKnowledge);
        var compactLeft = monkeys?.natural.x ?? fullLeft;
        var compactRight = knowledge?.natural.x ?? fullRight;

        // With all of them in, 8 buttons; the reference layout drops 2, leaving 6 buttons = count - 3 gaps.
        var referenceGaps = Mathf.Max(1, slots.Count - 3);
        var idealGap = (compactRight - compactLeft) / referenceGaps;

        var showing = slots.Where(s => s.visual.gameObject.activeInHierarchy)
            .OrderBy(s => s.isMods ? 1 : 0)
            .ThenBy(s => s.natural.x)
            .ToList();
        if (showing.Count == 0) return;

        var play = showing.FirstOrDefault(s => s.isPlay);
        if (MainMenuCleanup.KeepPlayCentered && play != null)
        {
            SpaceAroundPlay(showing, play, idealGap, fullLeft, fullRight);
            return;
        }

        float gap, middle;
        if (showing.Count - 1 <= referenceGaps)
        {
            gap = idealGap;
            middle = (compactLeft + compactRight) / 2;
        }
        else
        {
            gap = (fullRight - fullLeft) / (showing.Count - 1);
            middle = (fullLeft + fullRight) / 2;
        }

        var start = middle - gap * (showing.Count - 1) / 2;
        for (var i = 0; i < showing.Count; i++)
        {
            MoveVisualTo(showing[i], start + gap * i, null);
        }
    }

    /// <summary>
    /// "Keep Play Centered": Play stays where the game puts it, and the buttons on each side line up away from it
    /// at the usual gap, squeezing only if a side would run past the row's original end.
    /// </summary>
    private static void SpaceAroundPlay(List<Slot> showing, Slot play, float idealGap, float fullLeft, float fullRight)
    {
        var center = play.natural.x;
        var left = showing.Where(s => s != play && !s.isMods && s.natural.x < center)
            .OrderByDescending(s => s.natural.x).ToList();
        var right = showing.Where(s => s != play && (s.isMods || s.natural.x >= center))
            .OrderBy(s => s.isMods ? 1 : 0).ThenBy(s => s.natural.x).ToList();

        var gap = idealGap;
        if (left.Count > 0) gap = Mathf.Min(gap, (center - fullLeft) / left.Count);
        if (right.Count > 0) gap = Mathf.Min(gap, (fullRight - center) / right.Count);

        MoveVisualTo(play, center, null);
        for (var i = 0; i < left.Count; i++) MoveVisualTo(left[i], center - gap * (i + 1), null);
        for (var i = 0; i < right.Count; i++) MoveVisualTo(right[i], center + gap * (i + 1), null);
    }

    /// <summary>
    /// Moves the left column's buttons up into the spots of removed ones above them, in order, each staying at
    /// its own left/right position. (This is what moves the Trophy Store up when the Store is removed.)
    /// Buttons that share a spot (the Store has a second, usually hidden button on top of it) count as one spot
    /// and move together, so nothing gets stacked on top of something else.
    /// In edit mode a removed button shows faded, so the column stays put until you press Done.
    /// </summary>
    private static void StackLeftColumn()
    {
        var slots = LeftColumn.Where(s => s.visual != null && s.moved.root != null).ToList();
        if (slots.Count < 2) return;
        MeasureNatural(slots);

        var spots = new List<List<Slot>>();
        foreach (var slot in slots.OrderByDescending(s => s.natural.y))
        {
            var spot = spots.LastOrDefault();
            var tolerance = WorldSize(slot.visual).y * 0.5f;
            if (spot != null && Mathf.Abs(spot[0].natural.y - slot.natural.y) < tolerance) spot.Add(slot);
            else spots.Add([slot]);
        }

        var places = spots.Select(spot => spot[0].natural.y).ToList();

        // With the avatar, level and XP bar removed, the column can start up where the avatar was.
        var freeTop = FreeSpotAbovePlayerInfo();

        // Not right up at the avatar's middle (that's at the very top of the screen): one usual step above the
        // current top spot, if there's room for it.
        var step = places.Count > 1 ? (places[0] - places[places.Count - 1]) / (places.Count - 1) : columnButtonSize.y * 1.08f;
        if (freeTop.HasValue) freeTop = Mathf.Min(freeTop.Value, places[0] + step);
        if (freeTop.HasValue && freeTop.Value > places[0] + columnButtonSize.y * 0.25f) places.Insert(0, freeTop.Value);

        var showing = spots.Where(spot => spot.Any(IsVisible)).ToList();
        for (var i = 0; i < showing.Count; i++)
        {
            var shift = places[i] - showing[i][0].natural.y;
            foreach (var slot in showing[i])
            {
                MoveVisualTo(slot, null, slot.natural.y + shift);
            }
        }
    }

    /// <summary>
    /// How high the top of the left column can go: where the avatar was, but never over anything of the player
    /// info that's still showing in the column's way (your name sits just under the avatar, for example).
    /// Null when the player info isn't there.
    /// </summary>
    private static float? FreeSpotAbovePlayerInfo()
    {
        if (avatar == null || avatar.gameObject.activeInHierarchy) return null;
        var playerInfo = avatar.parent;
        var picture = avatar.Find("Image");
        var top = Center((picture != null ? picture : avatar).Cast<RectTransform>()).y;
        var gap = columnButtonSize.y * 0.08f;

        for (var i = 0; i < playerInfo.childCount; i++)
        {
            var part = playerInfo.GetChild(i);
            if (!part.gameObject.activeInHierarchy) continue;
            foreach (var graphic in part.GetComponentsInChildren<Graphic>())
            {
                if (!MenuCleaner.IsDrawn(graphic)) continue;
                var rect = graphic.rectTransform;
                Vector2 min = rect.TransformPoint(rect.rect.min);
                Vector2 max = rect.TransformPoint(rect.rect.max);
                if (Mathf.Max(min.x, max.x) < columnLeft || Mathf.Min(min.x, max.x) > columnRight) continue;
                top = Mathf.Min(top, Mathf.Min(min.y, max.y) - columnButtonSize.y / 2 - gap);
            }
        }
        return top;
    }

    /// <summary>
    /// Whether a slot shows anything: it's switched on and has a graphic you can see. Some buttons are switched
    /// on but invisible (a see-through hit box, an empty badge); those don't hold a spot.
    /// </summary>
    private static bool IsVisible(Slot slot)
    {
        if (!slot.moved.root.gameObject.activeInHierarchy || !slot.visual.gameObject.activeInHierarchy) return false;
        foreach (var graphic in slot.visual.GetComponentsInChildren<Graphic>())
        {
            if (MenuCleaner.IsDrawn(graphic)) return true;
        }
        return false;
    }

    /// <summary>What the left column is made of, for the layout file.</summary>
    internal static string Describe()
    {
        if (LeftColumn.Count == 0) return "Left column: not found (Store button missing?)";
        var slots = LeftColumn.Where(s => s.visual != null && s.moved.root != null).ToList();
        MeasureNatural(slots);
        var lines = slots.OrderByDescending(s => s.natural.y)
            .Select(s =>
            {
                var now = Center(s.visual);
                return $"  {Path(s.moved.root)} (button: {s.visual.name}) natural=({s.natural.x:0.##},{s.natural.y:0.##}) " +
                       $"now=({now.x:0.##},{now.y:0.##}) size={WorldSize(s.visual)} " +
                       (IsVisible(s) ? "visible" : "NOT VISIBLE") +
                       (s.moved.root.gameObject.activeInHierarchy ? "" : " (off)");
            });
        return "Left column (top to bottom):\n" + string.Join("\n", lines);
    }

    private static string Path(Transform t)
    {
        var path = t.name;
        for (var p = t.parent; p != null && p != menu.transform; p = p.parent) path = p.name + "/" + path;
        return path;
    }

    /// <summary>
    /// With the avatar removed, everything beside it slides left so it starts where the avatar started.
    /// </summary>
    private static void ShiftPlayerInfo()
    {
        if (avatar == null || PlayerInfoParts.Count == 0) return;

        if (avatar.gameObject.activeInHierarchy)
        {
            foreach (var part in PlayerInfoParts) RestoreOne(part);
            return;
        }

        if (!TryGetLeftEdge(avatar, out var avatarLeft)) return;

        // Where the parts' left edge would be if this mod hadn't moved them.
        var naturalLeft = float.MaxValue;
        foreach (var part in PlayerInfoParts)
        {
            if (part.root == null || !TryGetLeftEdge(part.root, out var left)) continue;
            var shift = part.root.position.x - NaturalWorld(part).x;
            naturalLeft = Mathf.Min(naturalLeft, left - shift);
        }
        if (naturalLeft == float.MaxValue || naturalLeft <= avatarLeft) return;

        var target = avatarLeft - naturalLeft;
        var relocateName = NameGetsOwnRow();
        foreach (var part in PlayerInfoParts)
        {
            if (part.root == null) continue;
            if (relocateName && part.root.Pointer == playerName.Pointer) continue;
            var natural = NaturalWorld(part);
            var wanted = new Vector3(natural.x + target, natural.y, part.root.position.z);
            if ((part.root.position - wanted).sqrMagnitude > Epsilon * Epsilon) part.root.position = wanted;
        }

        if (relocateName) MoveNameUp();
    }

    /// <summary>
    /// With the avatar, level and XP bar all removed, your name (if it's still showing) moves up into their row,
    /// just right of the left column, so the column can move up past it.
    /// </summary>
    private static bool NameGetsOwnRow() =>
        playerName != null && playerName.gameObject.activeInHierarchy &&
        (xpBar == null || !xpBar.gameObject.activeInHierarchy) &&
        (levelStar == null || !levelStar.gameObject.activeInHierarchy);

    private static void MoveNameUp()
    {
        var rect = playerName.Cast<RectTransform>();
        float textLeft, textMiddle;
        var text = playerName.GetComponent<NK_TextMeshProUGUI>();
        var bounds = text != null ? text.textBounds : default;
        if (text != null && bounds.size.x > 0)
        {
            textLeft = playerName.TransformPoint(bounds.min).x;
            textMiddle = playerName.TransformPoint(bounds.center).y;
        }
        else
        {
            textLeft = rect.TransformPoint(rect.rect.min).x;
            textMiddle = Center(rect).y;
        }

        var picture = avatar.Find("Image");
        var rowMiddle = Center((picture != null ? picture : avatar).Cast<RectTransform>()).y;
        var wantedLeft = columnRight + columnButtonSize.x * 0.15f;
        var delta = new Vector3(wantedLeft - textLeft, rowMiddle - textMiddle, 0);
        if (delta.sqrMagnitude > Epsilon * Epsilon) playerName.position += delta;
    }

    /// <summary>Whether something would show if <paramref name="root"/> were switched on (ignores root itself).</summary>
    private static bool ShownUnder(Transform t, Transform root)
    {
        for (var current = t; current != null && current.Pointer != root.Pointer; current = current.parent)
        {
            if (!current.gameObject.activeSelf) return false;
        }
        return true;
    }

    /// <summary>The leftmost edge of anything visible drawn under a transform (switched-off parts count for the avatar).</summary>
    private static bool TryGetLeftEdge(Transform root, out float left)
    {
        left = float.MaxValue;
        foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
        {
            if (!MenuCleaner.IsDrawn(graphic) || !ShownUnder(graphic.transform, root)) continue;
            var rect = graphic.rectTransform;
            left = Mathf.Min(left, rect.TransformPoint(rect.rect.min).x);
        }
        return left != float.MaxValue;
    }

    private static void Restore()
    {
        foreach (var part in PlayerInfoParts) RestoreOne(part);
        foreach (var slot in BottomRow.Concat(LeftColumn))
        {
            RestoreOne(slot.moved);
            foreach (var attached in slot.attached) RestoreOne(attached);
        }
    }

    private static void RestoreOne(Moved moved)
    {
        if (moved?.root == null) return;
        if (moved.root.localPosition != moved.originalLocal) moved.root.localPosition = moved.originalLocal;
    }

    #endregion
}
