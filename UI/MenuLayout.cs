using System.Collections.Generic;
using System.Linq;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using UnityEngine;

namespace MainMenuCleanup.UI;

/// <summary>
/// Moves main menu buttons around. Every move is re-checked each frame and is idempotent: positions are worked
/// out from where things were before this mod touched them, so screen size changes and the game's own aspect
/// ratio adjustments are followed instead of fought. Turning the setting off puts everything back.
/// </summary>
internal static class MenuLayout
{
    private const float Epsilon = 0.01f;

    private sealed class Moved
    {
        public Transform root;
        public Vector3 originalLocal;
    }

    private sealed class BottomButton
    {
        public RectTransform visual;
        public Moved moved;
        public bool isKnowledge;
        public bool isMods;
        public float naturalX;
    }

    private static MainMenu menu;
    private static readonly List<BottomButton> BottomButtons = [];
    private static Transform knowledgeVisual;
    private static Transform modsVisual;
    private static Moved trophyStore;
    private static Transform store;

    internal static void Reset()
    {
        Restore();
        menu = null;
        BottomButtons.Clear();
        knowledgeVisual = null;
        modsVisual = null;
        trophyStore = null;
        store = null;
    }

    internal static void Update(MainMenu mainMenu)
    {
        if (mainMenu == null) return;
        if (menu == null || menu.Pointer != mainMenu.Pointer)
        {
            Reset();
            menu = mainMenu;
            Collect();
        }

        if (!menu.gameObject.activeInHierarchy) return;

        if (!MainMenuCleanup.ReorganizeButtons)
        {
            Restore();
            return;
        }

        SpaceBottomRow();
        MoveTrophyStore();
    }

    private static void Collect()
    {
        // Every bottom-row button, hidden ones included: hidden ones still mark where the row starts and ends.
        var visuals = new List<Component>
        {
            menu.monkeysBtn, menu.heroesBtn, menu.legendsBtn, menu.playBtn,
            menu.coopBtn, menu.powersBtn, menu.knowledgeBtn
        };
        var mods = menu.transform.Find("BottomButtonGroup/Mods");
        var modsButton = mods == null ? null : mods.GetComponentInChildren<UnityEngine.UI.Button>(true);
        if (modsButton != null) visuals.Add(modsButton);
        knowledgeVisual = menu.knowledgeBtn == null ? null : menu.knowledgeBtn.transform;
        modsVisual = modsButton == null ? null : modsButton.transform;

        var tracked = visuals.Where(v => v != null).Select(v => v.transform).ToList();
        foreach (var visual in tracked)
        {
            var rect = visual.TryCast<RectTransform>();
            if (rect == null) continue;
            BottomButtons.Add(new BottomButton
            {
                visual = rect,
                moved = Track(OwnRoot(visual, tracked)),
                isKnowledge = knowledgeVisual != null && visual.Pointer == knowledgeVisual.Pointer,
                isMods = modsVisual != null && visual.Pointer == modsVisual.Pointer
            });
        }

        store = menu.transform.Find("Store");
        var trophy = menu.transform.Find("TrophyStore");
        if (trophy == null && menu.trophyStoreBtn != null)
        {
            trophy = OwnRoot(menu.trophyStoreBtn.transform, []);
        }
        if (trophy != null) trophyStore = Track(trophy);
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
            if (tracked.Any(other => other != visual && other.IsChildOf(parent))) break;
            current = parent;
        }
        return current;
    }

    private static Moved Track(Transform root) => new() {root = root, originalLocal = root.localPosition};

    /// <summary>Where the root would be in world space if this mod had never moved it.</summary>
    private static Vector3 NaturalWorld(Moved moved) =>
        moved.root.parent == null ? moved.originalLocal : moved.root.parent.TransformPoint(moved.originalLocal);

    private static float CenterX(RectTransform rect) => rect.TransformPoint(rect.rect.center).x;

    private static void SpaceBottomRow()
    {
        var buttons = BottomButtons.Where(b => b.visual != null && b.moved.root != null).ToList();
        if (buttons.Count < 2) return;

        foreach (var button in buttons)
        {
            var shift = button.moved.root.position.x - NaturalWorld(button.moved).x;
            button.naturalX = CenterX(button.visual) - shift;
        }

        // The row starts where Monkeys was. With Monkey Knowledge hidden, Mods takes Knowledge's old spot and that
        // becomes the right end of the row; otherwise the row keeps its full original width.
        var left = buttons.Min(b => b.naturalX);
        var right = buttons.Max(b => b.naturalX);
        var showing = buttons.Where(b => b.visual.gameObject.activeInHierarchy).OrderBy(b => b.naturalX).ToList();
        if (showing.Count == 0) return;

        var knowledge = buttons.FirstOrDefault(b => b.isKnowledge);
        var modsButton = showing.FirstOrDefault(b => b.isMods);
        if (knowledge != null && modsButton != null && !knowledge.visual.gameObject.activeInHierarchy)
        {
            right = knowledge.naturalX;
            showing.Remove(modsButton);
            showing.Add(modsButton);
        }

        for (var i = 0; i < showing.Count; i++)
        {
            var button = showing[i];
            var targetX = showing.Count == 1 ? (left + right) / 2 : left + (right - left) * i / (showing.Count - 1);
            var delta = targetX - CenterX(button.visual);
            if (Mathf.Abs(delta) > Epsilon)
            {
                button.moved.root.position += new Vector3(delta, 0, 0);
            }
        }
    }

    private static void MoveTrophyStore()
    {
        if (trophyStore?.root == null) return;

        // Only move up into the Store's row while the Store is hidden, so the two never overlap.
        if (store == null || !MainMenuCleanup.HideShop)
        {
            RestoreOne(trophyStore);
            return;
        }

        // Straight up: keep the Trophy Store's own X, take the Store's height.
        var natural = NaturalWorld(trophyStore);
        var target = new Vector3(natural.x, store.position.y, natural.z);
        if ((trophyStore.root.position - target).sqrMagnitude > Epsilon * Epsilon)
        {
            trophyStore.root.position = target;
        }
    }

    private static void Restore()
    {
        foreach (var button in BottomButtons) RestoreOne(button.moved);
        RestoreOne(trophyStore);
    }

    private static void RestoreOne(Moved moved)
    {
        if (moved?.root == null) return;
        if (moved.root.localPosition != moved.originalLocal) moved.root.localPosition = moved.originalLocal;
    }
}
