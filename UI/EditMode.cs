using System.Collections.Generic;
using System.Linq;
using BTD_Mod_Helper.Api.Components;
using BTD_Mod_Helper.Api.Enums;
using Il2Cpp;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MainMenuCleanup.UI;

/// <summary>
/// The "Edit Menu" button above Mods, and the edit mode it opens: a see-through layer over the whole screen
/// catches every click, so clicking a main menu element removes it instead of opening it. Removed menu elements
/// stay on screen faded while editing, and removed world items come back with a marker over them, so either can
/// be clicked again to bring it back; Done hides them for real.
/// </summary>
internal static class EditMode
{
    private const string ButtonName = "MainMenuCleanup_Edit";
    private const string ButtonLabel = "Edit Menu";
    private const float FadedAlpha = 0.3f;
    private const float EditButtonScale = 0.7f;

    private sealed class Fade
    {
        public GameObject gameObject;
        public CanvasGroup group;
        public bool addedByUs;
        public float previousAlpha;
    }

    private static GameObject editButton;
    private static NK_TextMeshProUGUI editLabel;
    private static Transform modsButton;
    private static RectTransform[] modsParts;
    private static RectTransform[] editParts;
    private static readonly Il2CppStructArray<Vector3> Corners = new(4);

    private static ModHelperPanel overlay;
    private static RectTransform bannerRect;
    private static Camera uiCamera;
    private const float BannerDefaultY = -420;
    private static Vector2? savedBannerPosition;
    private static bool dragging;
    private static bool dragMoved;
    private static Vector2 dragOffset;
    private static Vector2 dragStart;
    private static int dragEndFrame = -10;

    // Keyed by the native object pointer: two managed wrappers of the same GameObject aren't Equal.
    private static readonly Dictionary<System.IntPtr, Fade> Faded = new();

    internal static bool Active { get; private set; }

    internal static RectTransform OverlayRect => overlay == null ? null : overlay.RectTransform;

    internal static void Reset()
    {
        Exit();
        ModsDenied.Stop();
        editButton = null;
        editLabel = null;
        modsButton = null;
        modsParts = null;
        editParts = null;
    }

    internal static void Update(MainMenu menu)
    {
        UpdateEditButton(menu);
        UpdateBannerDrag();
        ModsDenied.Update(OverlayRect);
    }

    #region Edit button

    private static void UpdateEditButton(MainMenu menu)
    {
        if (modsButton == null)
        {
            modsButton = menu.transform.Find("BottomButtonGroup/Mods");
            if (modsButton == null) return;
            modsParts = BoundsParts(modsButton.gameObject);
        }

        if (editButton == null)
        {
            if (!MainMenuCleanup.ShowEditButton) return;
            editButton = CreateEditButton(modsButton.gameObject);
            editParts = BoundsParts(editButton);
        }

        var show = MainMenuCleanup.ShowEditButton && modsButton.gameObject.activeInHierarchy && !Active;
        if (editButton.activeSelf != show) editButton.SetActive(show);
        if (!show) return;

        // Mod Helper keeps writing "Mods (n)" into the label it was copied from; keep ours saying Edit Menu.
        if (editLabel != null && editLabel.text != ButtonLabel) editLabel.SetText(ButtonLabel);
        PlaceAboveMods();
    }

    /// <summary>A copy of Mod Helper's Mods button (itself a copy of Monkeys), so it matches the menu's style.</summary>
    private static GameObject CreateEditButton(GameObject mods)
    {
        var button = mods.Duplicate(mods.transform.parent);
        button.name = ButtonName;
        button.transform.localScale = mods.transform.localScale * EditButtonScale;

        // The Mods copy follows Monkey Knowledge's position; this one is placed above Mods instead.
        foreach (var match in button.GetComponentsInChildren<MatchLocalPosition>(true))
        {
            Object.Destroy(match);
        }

        // Mod Helper's update / load error badges.
        foreach (var child in button.GetComponentsInChildren<Transform>(true))
        {
            if (child.name.StartsWith("ParagonAvailable")) child.gameObject.SetActive(false);
        }

        var image = button.GetComponentInChildrenByName<Image>("Button");
        if (image != null) image.SetSprite(VanillaSprites.MapEditorBtn);

        // The label is the text that's showing; hidden ones (like the NEW ribbon's) come first in the hierarchy.
        editLabel = button.GetComponentInChildren<NK_TextMeshProUGUI>();
        if (editLabel != null)
        {
            editLabel.AutoLocalize = false;
            editLabel.localizeKey = ButtonLabel;
            editLabel.SetText(ButtonLabel);
        }

        var clickable = button.GetComponentInChildren<Button>(true);
        clickable.onClick.RemoveAllListeners();
        clickable.onClick.AddListener(new System.Action(Enter));

        return button;
    }

    /// <summary>Keeps the edit button (icon and label) sitting just above the Mods button, wherever Mods goes.</summary>
    private static void PlaceAboveMods()
    {
        if (!TryGetBounds(modsParts, out var modsMin, out var modsMax) ||
            !TryGetBounds(editParts, out var editMin, out var editMax)) return;

        var gap = (modsMax.y - modsMin.y) * 0.08f;
        var target = new Vector3((modsMin.x + modsMax.x) / 2, modsMax.y + gap, 0);
        var current = new Vector3((editMin.x + editMax.x) / 2, editMin.y, 0);
        var delta = target - current;
        if (delta.sqrMagnitude > 0.0001f) editButton.transform.position += delta;
    }

    /// <summary>The parts of a button that make up its visible box: the icon and the label that's showing.</summary>
    private static RectTransform[] BoundsParts(GameObject root)
    {
        var parts = new List<RectTransform>();
        var button = root.GetComponentInChildren<Button>(true);
        if (button != null) parts.Add(button.transform.Cast<RectTransform>());
        var text = root.GetComponentInChildren<NK_TextMeshProUGUI>();
        if (text != null) parts.Add(text.rectTransform);
        return parts.ToArray();
    }

    /// <summary>World-space box around a button's icon and label.</summary>
    private static bool TryGetBounds(RectTransform[] parts, out Vector2 min, out Vector2 max)
    {
        min = new Vector2(float.MaxValue, float.MaxValue);
        max = new Vector2(float.MinValue, float.MinValue);
        if (parts == null || parts.Length == 0) return false;

        foreach (var part in parts)
        {
            if (part == null) return false;
            part.GetWorldCorners(Corners);
            foreach (var corner in Corners)
            {
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner);
            }
        }
        return true;
    }

    #endregion

    #region Edit mode

    internal static void Enter()
    {
        var menu = MenuCleaner.Menu;
        if (Active || menu == null) return;
        Active = true;

        foreach (var go in MenuCleaner.RevealHidden()) SetFaded(go, true);
        foreach (var key in HiddenStore.Keys)
        {
            if (OutsideHider.IsUiKey(key)) continue;
            var go = MenuCleaner.Resolve(key);
            if (go != null && go.activeSelf) SetFaded(go, true);
            foreach (var attachment in MenuCleaner.AttachmentsOf(key))
            {
                if (attachment != null && attachment.activeSelf) SetFaded(attachment, true);
            }
        }

        BuildOverlay(menu);
    }

    internal static void Exit()
    {
        if (!Active) return;
        Active = false;

        foreach (var fade in Faded.Values.ToList()) SetFaded(fade.gameObject, false);
        Faded.Clear();
        ModsDenied.Stop();

        if (overlay != null) Object.Destroy(overlay.gameObject);
        overlay = null;
        bannerRect = null;
        dragging = false;

        MenuCleaner.Refresh();
    }

    private static void BuildOverlay(MainMenu menu)
    {
        var rootCanvas = menu.GetComponentInParent<Canvas>().rootCanvas;
        uiCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;

        // Invisible, but it takes every click on the screen. Its own canvas sorts it above every other screen,
        // so clicks on the monkey money counter or your rank reach it instead of opening those.
        overlay = ModHelperPanel.Create(new Info("MainMenuCleanup_EditOverlay", InfoPreset.FillParent));
        overlay.transform.SetParent(rootCanvas.transform, false);
        overlay.transform.SetAsLastSibling();
        var canvas = overlay.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 32000;
        overlay.gameObject.AddComponent<GraphicRaycaster>();

        var catcher = overlay.AddComponent<Image>();
        catcher.color = new Color(0, 0, 0, 0);
        var catcherButton = overlay.AddComponent<Button>();
        catcherButton.transition = Selectable.Transition.None;
        catcherButton.onClick.AddListener(new System.Action(OnClick));

        // Small and draggable, so it can be moved off whatever it covers. It remembers where you left it.
        var banner = overlay.AddPanel(new Info("Banner", 0, BannerDefaultY, 1560, 210, new Vector2(0.5f, 1)),
            VanillaSprites.MainBGPanelBlue);
        bannerRect = banner.RectTransform;
        if (savedBannerPosition.HasValue) bannerRect.anchoredPosition = savedBannerPosition.Value;

        banner.AddText(new Info("Hint", -260, 0, 980, 190),
            "Click anything to remove it. Click faded or marked things to bring them back.\nDrag this bar to move it.",
            40);

        var reset = banner.AddButton(new Info("Reset", 380, 0, 220, 120), VanillaSprites.RedBtnLong,
            new System.Action(ResetAll));
        reset.AddText(new Info("Text", InfoPreset.FillParent), "Reset", 48);

        var done = banner.AddButton(new Info("Done", 620, 0, 220, 120), VanillaSprites.GreenBtnLong,
            new System.Action(Exit));
        done.AddText(new Info("Text", InfoPreset.FillParent), "Done", 48);
    }

    /// <summary>Drags the banner while the mouse is held on its background (not on its buttons).</summary>
    private static void UpdateBannerDrag()
    {
        if (!Active || overlay == null || bannerRect == null)
        {
            dragging = false;
            return;
        }

        Vector2 mouse = Input.mousePosition;
        if (!dragging && Input.GetMouseButtonDown(0))
        {
            var results = mouse.Raycast();
            var top = results.Count > 0 ? results[0].gameObject : null;
            if (top != null && top.transform.IsChildOf(bannerRect))
            {
                var button = top.GetComponentInParent<Button>();
                if ((button == null || button.transform == overlay.transform) && ToOverlay(mouse, out var local))
                {
                    dragging = true;
                    dragMoved = false;
                    dragOffset = (Vector2) bannerRect.localPosition - local;
                    dragStart = mouse;
                }
            }
        }

        if (!dragging) return;

        if (Input.GetMouseButton(0))
        {
            if (ToOverlay(mouse, out var local)) bannerRect.localPosition = local + dragOffset;
            if ((mouse - dragStart).sqrMagnitude > 25) dragMoved = true;
        }
        else
        {
            dragging = false;
            savedBannerPosition = bannerRect.anchoredPosition;
            if (dragMoved) dragEndFrame = Time.frameCount;
        }
    }

    private static bool ToOverlay(Vector2 screen, out Vector2 local) =>
        RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay.RectTransform, screen, uiCamera, out local);

    private static void OnClick()
    {
        if (!Active || overlay == null) return;

        // Letting go of the banner after dragging it counts as a click wherever the mouse ended up; ignore it.
        if (dragging || Time.frameCount - dragEndFrame <= 1) return;
        var pointer = Input.mousePosition;

        // Topmost first; skip edit mode's own layer and the edit button.
        foreach (var result in pointer.Raycast())
        {
            var hit = result.gameObject;
            if (hit == null) continue;

            // A click on the banner's background lands here too; it shouldn't remove what's under the banner.
            if (hit.transform.IsChildOf(overlay.transform))
            {
                if (hit.transform == overlay.transform) continue;
                return;
            }
            if (IsEditButton(hit)) continue;

            var element = MenuCleaner.ElementFor(hit);
            if (element == null) continue;

            // A button's click area can reach past its picture, under something drawn on top of it (the avatar's
            // reaches under your level). If what's actually drawn there belongs to something else, that's what
            // was clicked.
            if (MenuCleaner.InMenu(hit))
            {
                var drawnOnTop = MenuCleaner.GraphicAt(pointer, editButton);
                var onTopElement = drawnOnTop == null || drawnOnTop.transform.IsChildOf(element.transform)
                    ? null
                    : MenuCleaner.ElementFor(drawnOnTop);
                if (onTopElement != null) element = onTopElement;
            }

            Pick(element);
            return;
        }

        // Nothing clickable in the menu UI was under the cursor: try the 3D world (TV, daily chest, monkeys...).
        var worldKey = WorldHider.KeyAt(pointer);
        if (worldKey != null)
        {
            if (HiddenStore.Contains(worldKey)) HiddenStore.Remove(worldKey);
            else HiddenStore.Add(worldKey);
            return;
        }

        // Pictures and text that don't take clicks (your level, the XP bar...) never show up in the click check
        // above, so last of all look for whatever menu graphic is drawn under the cursor. This comes after the
        // world so see-through decorations over the world can't get in the way of clicking world things.
        var drawn = MenuCleaner.GraphicAt(pointer, editButton);
        var drawnElement = drawn == null ? null : MenuCleaner.ElementFor(drawn);
        if (drawnElement != null) Pick(drawnElement);
    }

    private static bool IsEditButton(GameObject go) => editButton != null && go.transform.IsChildOf(editButton.transform);

    private static void Pick(GameObject element)
    {
        // Mods is the only way into Mod Settings (and its Reset), so it can't be removed.
        if (element.name == "Mods" && element.transform.parent != null &&
            element.transform.parent.name == "BottomButtonGroup")
        {
            ModsDenied.Play(element);
            return;
        }

        Toggle(element);
    }

    private static void Toggle(GameObject element)
    {
        var key = MenuCleaner.KeyFor(element);
        var hide = !HiddenStore.Contains(key);
        if (hide) MenuCleaner.Hide(key);
        else MenuCleaner.Show(key);

        // Shared-screen things fade through OutsideHider instead.
        if (OutsideHider.IsUiKey(key)) return;

        SetFaded(element, hide);
        foreach (var attachment in MenuCleaner.AttachmentsOf(key)) SetFaded(attachment, hide);
    }

    private static void ResetAll()
    {
        foreach (var fade in Faded.Values.ToList()) SetFaded(fade.gameObject, false);
        MenuCleaner.ShowAll();
    }

    private static void SetFaded(GameObject go, bool faded)
    {
        if (go == null) return;

        if (faded)
        {
            if (Faded.ContainsKey(go.Pointer)) return;
            var group = go.GetComponent<CanvasGroup>();
            var added = group == null;
            if (added) group = go.AddComponent<CanvasGroup>();
            Faded[go.Pointer] = new Fade {gameObject = go, group = group, addedByUs = added, previousAlpha = group.alpha};
            group.alpha = FadedAlpha;
        }
        else if (Faded.Remove(go.Pointer, out var fade) && fade.group != null)
        {
            if (fade.addedByUs) Object.Destroy(fade.group);
            else fade.group.alpha = fade.previousAlpha;
        }
    }

    #endregion
}
