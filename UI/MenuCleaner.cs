using System.Collections.Generic;
using System.Linq;
using BTD_Mod_Helper;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Main.EventPanel;
using UnityEngine;
using UnityEngine.UI;

namespace MainMenuCleanup.UI;

/// <summary>
/// Keeps the elements listed in <see cref="HiddenStore"/> hidden and runs the per-frame parts of the mod.
/// Elements are turned off (SetActive false), never destroyed: the game keeps references to them and would throw
/// if they were gone. Showing an element again only turns back on what this mod turned off, so anything the game
/// hides by itself (a locked Monkey Knowledge button, say) stays the game's call.
/// </summary>
internal static class MenuCleaner
{
    private static MainMenu mainMenu;
    private static readonly Dictionary<string, GameObject> Resolved = new();
    private static readonly HashSet<string> HiddenByUs = [];
    private static readonly Dictionary<string, List<GameObject>> Attachments = new();
    private static readonly HashSet<System.IntPtr> AttachmentsHiddenByUs = [];

    internal static MainMenu Menu => mainMenu;

    /// <summary>Remembers the main menu so its elements can be found again after it reloads.</summary>
    internal static void SetMainMenu(MainMenu menu)
    {
        if (menu == null) return;
        if (mainMenu != null && mainMenu.Pointer == menu.Pointer) return;

        EditMode.Reset();
        mainMenu = menu;
        Resolved.Clear();
        HiddenByUs.Clear();
        Attachments.Clear();
        AttachmentsHiddenByUs.Clear();
        MenuLayout.Reset();
        WorldHider.Reset();
        Diagnostics.Reset();
    }

    /// <summary>Applies the hidden list now instead of waiting for the next frame.</summary>
    internal static void Refresh() => Enforce();

    /// <summary>
    /// Runs every frame while the main menu exists: switches hidden elements back off if the game re-enabled
    /// them, then keeps the layout, the TV and the edit button up to date.
    /// </summary>
    internal static void Enforce()
    {
        if (mainMenu == null)
        {
            // Left the main menu for good (into a game): give the shared screens their things back.
            OutsideHider.Update(false, false);
            return;
        }

        if (!EditMode.Active)
        {
            foreach (var key in HiddenStore.Keys)
            {
                if (IsWorldKey(key) || OutsideHider.IsUiKey(key)) continue;
                var go = Resolve(key);
                if (go == null) continue;
                if (go.activeSelf)
                {
                    go.SetActive(false);
                    HiddenByUs.Add(key);
                }

                foreach (var attachment in AttachmentsOf(key))
                {
                    if (attachment == null || !attachment.activeSelf) continue;
                    attachment.SetActive(false);
                    AttachmentsHiddenByUs.Add(attachment.Pointer);
                }
            }
        }

        // Hiding first, so the layout below already knows which buttons are showing.
        MenuLayout.Update(mainMenu);
        OutsideHider.Update(mainMenu.gameObject.activeInHierarchy, EditMode.Active);
        WorldHider.Update(EditMode.Active, EditMode.OverlayRect);
        EditMode.Update(mainMenu);
        Diagnostics.Update(mainMenu);
    }

    /// <summary>Finds the element a key points to, or null if it isn't there (yet).</summary>
    internal static GameObject Resolve(string key)
    {
        if (mainMenu == null || IsWorldKey(key)) return null;
        if (OutsideHider.IsUiKey(key)) return OutsideHider.Resolve(key);
        if (Resolved.TryGetValue(key, out var cached) && cached != null) return cached;

        GameObject found;
        if (key == HiddenStore.EventPanelKey)
        {
            var panel = mainMenu.GetComponentInChildren<MainMenuEventPanel>(true);
            found = panel == null ? null : panel.gameObject;
        }
        else
        {
            var child = mainMenu.transform.Find(key);
            found = child == null ? null : child.gameObject;
        }

        if (found != null) Resolved[key] = found;
        return found;
    }

    /// <summary>Keys for things in the 3D menu world, which <see cref="WorldHider"/> handles.</summary>
    internal static bool IsWorldKey(string key) =>
        key == HiddenStore.TvKey || key == HiddenStore.QuestsKey || key.StartsWith(HiddenStore.WorldPrefix);

    /// <summary>The key to save for an element of the main menu.</summary>
    internal static string KeyFor(GameObject element)
    {
        if (!element.transform.IsChildOf(mainMenu.transform)) return OutsideHider.KeyFor(element);
        if (element.GetComponent<MainMenuEventPanel>() != null) return HiddenStore.EventPanelKey;

        var path = element.name;
        for (var parent = element.transform.parent; parent != null && parent != mainMenu.transform; parent = parent.parent)
        {
            path = parent.name + "/" + path;
        }
        return path;
    }

    /// <summary>
    /// The thing to hide when <paramref name="hit"/> is clicked: the whole sidebar for anything in the event
    /// panel, otherwise the biggest piece of the menu around it that holds no other button. That makes a click
    /// on a button's icon, text or pip hide the whole button, but never its neighbours too.
    /// </summary>
    internal static GameObject ElementFor(GameObject hit)
    {
        if (mainMenu == null || hit == null) return null;
        var menuTransform = mainMenu.transform;
        if (hit.transform == menuTransform || menuTransform.IsChildOf(hit.transform)) return null;

        // Clicking a hidden (faded) element always brings that element back, whatever part of it was hit,
        // including a badge that went with it.
        foreach (var key in HiddenStore.Keys)
        {
            var hidden = Resolve(key);
            if (hidden == null) continue;
            if (hit.transform.IsChildOf(hidden.transform)) return hidden;
            if (AttachmentsOf(key).Any(a => a != null && hit.transform.IsChildOf(a.transform))) return hidden;
        }

        if (!hit.transform.IsChildOf(menuTransform)) return OutsideElementFor(hit);

        // A badge on top of a button means that button.
        foreach (var badge in Badges(mainMenu))
        {
            if (badge == null || !hit.transform.IsChildOf(badge.transform)) continue;
            var owner = menuTransform.GetComponentsInChildren<Selectable>(true)
                .Where(s => !s.transform.IsChildOf(badge.transform))
                .FirstOrDefault(s => AttachmentsOf(mainMenu, s.transform).Any(a => a.Pointer == badge.Pointer));
            if (owner != null) return ElementFor(owner.gameObject);
        }

        var panel = hit.GetComponentInParent<MainMenuEventPanel>();
        if (panel != null && panel.transform.IsChildOf(menuTransform)) return panel.gameObject;

        var limit = hit.GetComponentInParent<Selectable>() != null ? 1 : 0;
        var current = hit.transform;
        while (current.parent != null && current.parent != menuTransform && current.parent.name != "BottomButtonGroup" &&
               current.parent.GetComponentsInChildren<Selectable>(true).Length <= limit)
        {
            current = current.parent;
        }
        return current.gameObject;
    }

    /// <summary>
    /// Something on another screen drawn over the main menu (monkey money, your rank...): the biggest piece
    /// around the click that holds at most one button, so the counter's icon, number and + button go together.
    /// Invisible click blockers and full-screen backgrounds are skipped.
    /// </summary>
    private static GameObject OutsideElementFor(GameObject hit)
    {
        if (!LooksVisible(hit) || CoversMostOfScreen(hit.transform)) return null;

        var current = hit.transform;
        while (current.parent != null && current.parent.parent != null &&
               !mainMenu.transform.IsChildOf(current.parent) &&
               current.parent.GetComponent<Canvas>() == null &&
               current.parent.GetComponentsInChildren<Selectable>(true).Length <= 1 &&
               !CoversMostOfScreen(current.parent))
        {
            current = current.parent;
        }
        return current.gameObject;
    }

    private static bool LooksVisible(GameObject go)
    {
        var graphic = go.GetComponent<Graphic>();
        if (!IsDrawn(graphic)) return false;
        var alpha = 1f;
        foreach (var group in go.GetComponentsInParent<CanvasGroup>()) alpha *= group.alpha;
        return alpha > 0.05f;
    }

    private static bool CoversMostOfScreen(Transform transform)
    {
        var rect = transform.TryCast<RectTransform>();
        if (rect == null) return false;
        var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
        rect.GetWorldCorners(corners);
        var canvas = rect.GetComponentInParent<Canvas>();
        var camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
        var area = Mathf.Abs(max.x - min.x) * Mathf.Abs(max.y - min.y);
        return area > Screen.width * Screen.height * 0.4f;
    }

    /// <summary>
    /// The topmost visible picture or text of the main menu drawn at a screen point, whether or not it takes
    /// clicks. Later in the hierarchy draws on top, so the last match wins. Full-screen backgrounds are skipped.
    /// </summary>
    internal static GameObject GraphicAt(Vector3 screenPoint, GameObject skip)
    {
        if (mainMenu == null) return null;

        GameObject found = null;
        foreach (var graphic in mainMenu.GetComponentsInChildren<Graphic>())
        {
            if (!IsDrawn(graphic)) continue;
            if (skip != null && graphic.transform.IsChildOf(skip.transform)) continue;

            var canvas = graphic.canvas;
            var camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (!RectTransformUtility.RectangleContainsScreenPoint(graphic.rectTransform, screenPoint, camera)) continue;
            if (CoversMostOfScreen(graphic.transform)) continue;

            found = graphic.gameObject;
        }
        return found;
    }

    /// <summary>
    /// Whether a graphic actually puts something on screen. Click areas are often made of NonDrawingGraphic,
    /// which draws nothing (the avatar's stretches under your level and XP bar).
    /// </summary>
    internal static bool IsDrawn(Graphic graphic) =>
        graphic != null && graphic.enabled && graphic.color.a >= 0.05f &&
        graphic.GetIl2CppType().Name != "NonDrawingGraphic";

    internal static bool InMenu(GameObject go) => mainMenu != null && go.transform.IsChildOf(mainMenu.transform);

    internal static void Hide(string key) => HiddenStore.Add(key);

    internal static void Show(string key)
    {
        HiddenStore.Remove(key);
        var go = Resolve(key);
        if (go != null && HiddenByUs.Remove(key)) go.SetActive(true);
        foreach (var attachment in AttachmentsOf(key))
        {
            if (attachment != null && AttachmentsHiddenByUs.Remove(attachment.Pointer)) attachment.SetActive(true);
        }
    }

    /// <summary>
    /// The game's badges that sit on top of a menu element without being inside it (the Trophy Store's
    /// limited-time clock, the Store's pip and event badge, the settings notification), found by whether the
    /// badge is drawn over the element. They're hidden, faded and moved along with it.
    /// </summary>
    internal static List<GameObject> AttachmentsOf(string key)
    {
        if (mainMenu == null || IsWorldKey(key) || OutsideHider.IsUiKey(key)) return [];
        if (Attachments.TryGetValue(key, out var cached)) return cached;

        var element = Resolve(key);
        if (element == null) return [];
        var found = AttachmentsOf(mainMenu, element.transform);
        Attachments[key] = found;
        return found;
    }

    internal static List<GameObject> AttachmentsOf(MainMenu menu, Transform element)
    {
        var found = new List<GameObject>();
        var area = BadgeArea(element);
        if (area == null) return found;

        foreach (var badge in Badges(menu))
        {
            if (badge == null || badge.transform.IsChildOf(element) || element.IsChildOf(badge.transform)) continue;
            var rect = badge.transform.TryCast<RectTransform>();
            if (rect == null) continue;
            Vector2 center = rect.TransformPoint(rect.rect.center);
            if (area.Value.Contains(center)) found.Add(badge);
        }

        // A picture or text with no button that sits on top of another one is one thing to the eye
        // (your level number on its star), so they go together.
        var ownRect = element.TryCast<RectTransform>();
        if (element.parent != null && ownRect != null && element.GetComponentInChildren<Selectable>(true) == null)
        {
            var ownArea = WorldRect(ownRect);
            for (var i = 0; i < element.parent.childCount; i++)
            {
                var sibling = element.parent.GetChild(i);
                if (sibling.Pointer == element.Pointer || sibling.GetComponentInChildren<Selectable>(true) != null) continue;
                var siblingRect = sibling.TryCast<RectTransform>();
                if (siblingRect == null) continue;
                var siblingArea = WorldRect(siblingRect);
                if (ownArea.Contains(siblingArea.center) || siblingArea.Contains(ownArea.center))
                {
                    found.Add(sibling.gameObject);
                }
            }
        }
        return found;
    }

    private static Rect WorldRect(RectTransform rect)
    {
        Vector2 min = rect.TransformPoint(rect.rect.min);
        Vector2 max = rect.TransformPoint(rect.rect.max);
        return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
    }

    private static IEnumerable<GameObject> Badges(MainMenu menu) =>
    [
        menu.trophyStoreLimitedTimeObj, menu.mrBeastEventStoreObj, menu.storePip, menu.settingsBtnNotify
    ];

    /// <summary>The element's button area, grown by a third so badges hanging off its corner still count.</summary>
    private static Rect? BadgeArea(Transform element)
    {
        var selectable = element.GetComponentInChildren<Selectable>(true);
        var rect = (selectable != null ? selectable.transform : element).TryCast<RectTransform>();
        if (rect == null) return null;

        Vector2 min = rect.TransformPoint(rect.rect.min);
        Vector2 max = rect.TransformPoint(rect.rect.max);
        var size = new Vector2(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y));
        var center = (min + max) / 2;
        return new Rect(center - size * (1.33f / 2), size * 1.33f);
    }

    /// <summary>Turns back on what this mod hid, so edit mode can show it faded.</summary>
    internal static List<GameObject> RevealHidden()
    {
        var revealed = new List<GameObject>();
        foreach (var key in HiddenStore.Keys)
        {
            var go = Resolve(key);
            if (go == null) continue;
            if (HiddenByUs.Remove(key))
            {
                go.SetActive(true);
                revealed.Add(go);
            }

            foreach (var attachment in AttachmentsOf(key))
            {
                if (attachment == null || !AttachmentsHiddenByUs.Remove(attachment.Pointer)) continue;
                attachment.SetActive(true);
                revealed.Add(attachment);
            }
        }
        return revealed;
    }

    /// <summary>Shows everything again (Reset in edit mode and in the mod settings).</summary>
    internal static void ShowAll()
    {
        foreach (var key in HiddenStore.Keys.ToList()) Show(key);
        HiddenStore.Clear();
    }

    /// <summary>The "Log Main Menu Layout" button: writes the layout file now.</summary>
    internal static void LogLayout()
    {
        if (mainMenu != null && mainMenu.gameObject.activeInHierarchy) Diagnostics.Write(mainMenu);
        else Diagnostics.Request();
    }
}
