using System.Collections.Generic;
using System.Linq;
using BTD_Mod_Helper.Api.Components;
using BTD_Mod_Helper.Api.Enums;
using Il2CppAssets.Scripts.Unity.UI_New.Main.WorldItems;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MainMenuCleanup.UI;

/// <summary>
/// Hides clickable things in the 3D main menu world: the TV, the daily chest, quest monkeys, gift boxes and the
/// other monkeys and props you can click (everything the game builds on <see cref="InteractableObject"/>).
/// The world scene can finish loading after the menu opens, so it's searched every so often.
/// While editing, hidden ones come back with a marker over them so they can be clicked again.
/// </summary>
internal static class WorldHider
{
    private const int SearchEveryFrames = 30;
    private const float MarkerSize = 130;

    private sealed class Item
    {
        public InteractableObject interactable;
        public string key;
        public readonly List<GameObject> targets = [];
        public readonly HashSet<System.IntPtr> targetsHiddenByUs = [];
        public readonly List<GameObject> extras = [];
        public readonly HashSet<System.IntPtr> extrasHiddenByUs = [];
        public bool isTv;
        public bool isEasterEgg;
        public Collider[] ownColliders;
        public readonly List<Collider> eggCollidersOff = [];
        public Renderer[] renderers;
        public bool hiddenByUs;
        public readonly List<Collider> disabledColliders = [];
        public ModHelperButton marker;
    }

    private static readonly Dictionary<string, Item> Items = new();
    private static int framesUntilSearch;
    private static InteractionChecker checker;

    /// <summary>
    /// Called when a new main menu object appears. The 3D world can outlive the menu object (it does when you
    /// come back from Mod Settings, and the game makes the menu more than once while starting up), so put back
    /// everything this mod hid before forgetting it. Otherwise hidden things stay switched off and, being off,
    /// are never found again, which leaves them gone for good. The next search finds and hides them again.
    /// </summary>
    internal static void Reset()
    {
        foreach (var item in Items.Values)
        {
            DestroyMarker(item);
            SetEasterEggOff(item, false);
            if (item.hiddenByUs) Show(item);
        }
        Items.Clear();
        framesUntilSearch = 0;
        checker = null;
    }

    /// <summary>The camera the 3D menu world is drawn and clicked with.</summary>
    internal static Camera WorldCamera
    {
        get
        {
            if (checker == null) checker = Object.FindObjectOfType<InteractionChecker>();
            return checker != null && checker.sceneCamera != null ? checker.sceneCamera : Camera.main;
        }
    }

    /// <summary>The key for whatever world item was clicked, or null if the click hit nothing removable.</summary>
    internal static string KeyAt(Vector3 screenPoint)
    {
        var cameras = new List<Camera>();
        if (WorldCamera != null) cameras.Add(WorldCamera);
        cameras.AddRange(Camera.allCameras);

        foreach (var camera in cameras)
        {
            if (camera == null) continue;
            if (!Physics.Raycast(camera.ScreenPointToRay(screenPoint), out var hit, 10000f)) continue;
            var interactable = hit.collider.GetComponentInParent<InteractableObject>();
            if (interactable == null) continue;
            var key = KeyFor(interactable);
            Track(interactable, key);
            return key;
        }
        return null;
    }

    internal static void Update(bool editing, RectTransform overlay)
    {
        if (framesUntilSearch-- <= 0)
        {
            framesUntilSearch = SearchEveryFrames;
            Search();
        }

        foreach (var item in Items.Values)
        {
            if (item.interactable == null) continue;
            var hidden = HiddenStore.Contains(item.key);

            if (hidden && !editing) Hide(item);
            else if (item.hiddenByUs) Show(item);

            if (hidden && editing && overlay != null) PlaceMarker(item, overlay);
            else DestroyMarker(item);

            // Edit mode needs them clickable, to remove them.
            SetEasterEggOff(item, item.isEasterEgg && MainMenuCleanup.DisableEasterEggs && !editing);
        }
    }

    internal static string Describe() =>
        Items.Count == 0
            ? "World items: none found"
            : "World items:\n" + string.Join("\n", Items.Values.Select(item =>
                $"  {item.key}{(HiddenStore.Contains(item.key) ? " (hidden)" : "")}"));

    private static void Search()
    {
        foreach (var interactable in Object.FindObjectsOfType<InteractableObject>())
        {
            Track(interactable, KeyFor(interactable));
        }

        // Quest monkeys can show up after the menu has loaded; add them to the quest item as they appear.
        if (Items.TryGetValue(HiddenStore.QuestsKey, out var quests))
        {
            foreach (var monkey in Object.FindObjectsOfType<QuestMonkey>()) AddQuestSpot(quests, monkey);
        }
    }

    /// <summary>
    /// All the quest monkeys count as one thing: each quest spot (the monkeys, the ring they stand on and the
    /// "!" over them) is the whole object it sits in directly under the world's Interactive folder.
    /// </summary>
    private static void AddQuestSpot(Item item, InteractableObject monkey)
    {
        var spot = monkey.transform;
        while (spot.parent != null && spot.parent.name != "Interactive") spot = spot.parent;
        if (spot.parent == null)
        {
            var group = monkey.GetComponentInParent<QuestMonkeyGroup>();
            spot = group != null ? group.transform : monkey.transform;
        }

        if (item.targets.All(t => t == null || t.Pointer != spot.gameObject.Pointer))
        {
            item.targets.Add(spot.gameObject);
            item.renderers = item.targets.Where(t => t != null)
                .SelectMany(t => t.GetComponentsInChildren<Renderer>(true)).ToArray();
        }

        // A group's "!" pip and pulse can sit outside the spot.
        var questGroup = monkey.GetComponentInParent<QuestMonkeyGroup>();
        if (questGroup == null) return;
        foreach (var extra in new[] {questGroup.pulse, questGroup.questExclamationPointPip, questGroup.questTutorialPip})
        {
            if (extra == null || extra.transform.IsChildOf(spot)) continue;
            if (item.extras.All(e => e == null || e.Pointer != extra.Pointer)) item.extras.Add(extra);
        }
    }

    private static void Track(InteractableObject interactable, string key)
    {
        if (Items.TryGetValue(key, out var existing) && existing.interactable != null)
        {
            if (key == HiddenStore.QuestsKey) AddQuestSpot(existing, interactable);
            return;
        }

        var tv = interactable.TryCast<AnimatedSeriesTV>();
        var item = new Item
        {
            interactable = interactable,
            key = key,
            isTv = tv != null,
            isEasterEgg = interactable.TryCast<PlayInteractableClip>() != null ||
                          interactable.TryCast<PlayInteractableEffect>() != null,
            ownColliders = interactable.GetComponentsInChildren<Collider>(true)
                .Where(c => c.GetComponentInParent<InteractableObject>()?.Pointer == interactable.Pointer)
                .ToArray()
        };

        if (key == HiddenStore.QuestsKey)
        {
            AddQuestSpot(item, interactable);
        }
        else
        {
            item.targets.Add(TargetFor(interactable));
            item.renderers = item.targets[0].GetComponentsInChildren<Renderer>(true);
        }

        Items[key] = item;
    }

    /// <summary>
    /// What gets hidden for a clicked world item: the TV's screen, the whole quest spot for the event monkey
    /// (the click box is only part of it; the model, ring and "!" sit beside it in the QuestMonkey object),
    /// or else the item itself.
    /// </summary>
    private static GameObject TargetFor(InteractableObject interactable)
    {
        var tv = interactable.TryCast<AnimatedSeriesTV>();
        if (tv != null && tv.tvObject != null) return tv.tvObject;

        for (var t = interactable.transform; t.parent != null; t = t.parent)
        {
            if (t.parent.name == "Interactive" && t.name.Contains("QuestMonkey")) return t.gameObject;
        }
        return interactable.gameObject;
    }

    /// <summary>
    /// "#TV" for the TV (so saves from before world items were generic still work), "#Quests" for any quest
    /// monkey, otherwise the object's path
    /// in the scene, with [n] added where several siblings share a name.
    /// </summary>
    private static string KeyFor(InteractableObject interactable)
    {
        if (interactable.TryCast<AnimatedSeriesTV>() != null) return HiddenStore.TvKey;
        if (interactable.TryCast<QuestMonkey>() != null) return HiddenStore.QuestsKey;

        var parts = new List<string>();
        for (var t = TargetFor(interactable).transform; t != null; t = t.parent)
        {
            var name = t.name;
            if (t.parent != null)
            {
                var sameName = 0;
                var index = 0;
                for (var i = 0; i < t.parent.childCount; i++)
                {
                    var sibling = t.parent.GetChild(i);
                    if (sibling.name != name) continue;
                    if (sibling.Pointer == t.Pointer) index = sameName;
                    sameName++;
                }
                if (sameName > 1) name += $"[{index}]";
            }
            parts.Add(name);
        }
        parts.Reverse();
        return HiddenStore.WorldPrefix + string.Join("/", parts);
    }

    /// <summary>
    /// "Disable Easter Eggs": the world's click-only reactions (an animation, sound or effect and nothing else)
    /// lose their click boxes, so the game never sees them clicked.
    /// </summary>
    private static void SetEasterEggOff(Item item, bool off)
    {
        if (off)
        {
            foreach (var collider in item.ownColliders)
            {
                if (collider == null || !collider.enabled) continue;
                collider.enabled = false;
                item.eggCollidersOff.Add(collider);
            }
        }
        else if (item.eggCollidersOff.Count > 0)
        {
            foreach (var collider in item.eggCollidersOff)
            {
                if (collider != null) collider.enabled = true;
            }
            item.eggCollidersOff.Clear();
        }
    }

    private static void Hide(Item item)
    {
        foreach (var target in item.targets)
        {
            if (target == null || !target.activeSelf) continue;
            target.SetActive(false);
            item.targetsHiddenByUs.Add(target.Pointer);
            item.hiddenByUs = true;
        }

        foreach (var extra in item.extras)
        {
            if (extra == null || !extra.activeSelf) continue;
            extra.SetActive(false);
            item.extrasHiddenByUs.Add(extra.Pointer);
            item.hiddenByUs = true;
        }

        if (!item.isTv) return;

        // The TV's script would turn its screen back on, and its click box sits outside the screen object.
        if (item.interactable.enabled)
        {
            item.interactable.enabled = false;
            item.hiddenByUs = true;
        }
        foreach (var collider in item.interactable.GetComponents<Collider>())
        {
            if (!collider.enabled) continue;
            collider.enabled = false;
            item.disabledColliders.Add(collider);
            item.hiddenByUs = true;
        }
    }

    private static void Show(Item item)
    {
        foreach (var target in item.targets)
        {
            if (target != null && item.targetsHiddenByUs.Remove(target.Pointer)) target.SetActive(true);
        }
        foreach (var extra in item.extras)
        {
            if (extra != null && item.extrasHiddenByUs.Remove(extra.Pointer)) extra.SetActive(true);
        }
        if (item.isTv && item.interactable != null) item.interactable.enabled = true;
        foreach (var collider in item.disabledColliders)
        {
            if (collider != null) collider.enabled = true;
        }
        item.disabledColliders.Clear();
        item.hiddenByUs = false;
    }

    /// <summary>A "hidden" marker floating over the item while editing; clicking it brings the item back.</summary>
    private static void PlaceMarker(Item item, RectTransform overlay)
    {
        var camera = WorldCamera;
        if (camera == null || !TryGetTop(item, out var top))
        {
            DestroyMarker(item);
            return;
        }

        var screen = camera.WorldToScreenPoint(top);
        if (screen.z < 0)
        {
            if (item.marker != null) item.marker.gameObject.SetActive(false);
            return;
        }

        if (item.marker == null)
        {
            var key = item.key;
            item.marker = ModHelperButton.Create(new Info("HiddenMarker", MarkerSize), VanillaSprites.HideIcon,
                new System.Action(() => HiddenStore.Remove(key)));
            item.marker.transform.SetParent(overlay, false);
        }

        item.marker.gameObject.SetActive(true);
        var canvas = overlay.GetComponentInParent<Canvas>().rootCanvas;
        var uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, screen, uiCamera, out var local))
        {
            item.marker.RectTransform.localPosition = new Vector3(local.x, local.y + MarkerSize * 0.6f, 0);
        }
    }

    private static bool TryGetTop(Item item, out Vector3 top)
    {
        top = default;
        var found = false;
        var bounds = new Bounds();
        foreach (var renderer in item.renderers)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (!found) bounds = renderer.bounds;
            else bounds.Encapsulate(renderer.bounds);
            found = true;
        }

        if (!found)
        {
            var first = item.targets.FirstOrDefault(t => t != null);
            if (first == null) return false;
            top = first.transform.position;
            return true;
        }

        top = bounds.center + new Vector3(0, bounds.extents.y, 0);
        return true;
    }

    private static void DestroyMarker(Item item)
    {
        if (item.marker != null) Object.Destroy(item.marker.gameObject);
        item.marker = null;
    }
}
