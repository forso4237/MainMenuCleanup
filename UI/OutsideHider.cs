using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MainMenuCleanup.UI;

/// <summary>
/// Hides things that show on the main menu but belong to screens shared with other menus, like the monkey money
/// counter or your rank. They're only hidden while the main menu is showing, so every other menu keeps them.
/// They're made see-through and click-through (a CanvasGroup) instead of switched off, because the game switches
/// them on and off itself as menus change, and switching them back on would undo that.
/// </summary>
internal static class OutsideHider
{
    private const float FadedAlpha = 0.3f;
    private const int SearchEveryFrames = 30;

    private sealed class Applied
    {
        public CanvasGroup group;
        public bool addedByUs;
        public float alpha;
        public bool interactable;
        public bool blocksRaycasts;
    }

    private static readonly Dictionary<string, GameObject> Resolved = new();
    private static readonly Dictionary<string, Applied> Changed = new();
    private static int framesUntilSearch;

    internal static bool IsUiKey(string key) => key.StartsWith(HiddenStore.UiPrefix);

    /// <summary>The key for an element outside the main menu: its full path in the scene.</summary>
    internal static string KeyFor(GameObject element)
    {
        var path = element.name;
        for (var parent = element.transform.parent; parent != null; parent = parent.parent)
        {
            path = parent.name + "/" + path;
        }
        return HiddenStore.UiPrefix + path;
    }

    internal static GameObject Resolve(string key)
    {
        if (Resolved.TryGetValue(key, out var cached) && cached != null) return cached;
        var found = GameObject.Find("/" + key.Substring(HiddenStore.UiPrefix.Length));
        if (found != null) Resolved[key] = found;
        return found;
    }

    /// <param name="menuShowing">The main menu is the screen being shown.</param>
    /// <param name="editing">Edit mode is open: hidden elements show faded and stay clickable.</param>
    internal static void Update(bool menuShowing, bool editing)
    {
        foreach (var key in Changed.Keys.ToList())
        {
            if (!menuShowing || !HiddenStore.Contains(key)) Restore(key);
        }
        if (!menuShowing) return;

        var search = framesUntilSearch-- <= 0;
        if (search) framesUntilSearch = SearchEveryFrames;

        foreach (var key in HiddenStore.Keys)
        {
            if (!IsUiKey(key)) continue;
            var go = Resolved.TryGetValue(key, out var cached) && cached != null ? cached : search ? Resolve(key) : null;
            if (go == null) continue;
            Apply(key, go, editing);
        }
    }

    private static void Apply(string key, GameObject go, bool editing)
    {
        if (!Changed.TryGetValue(key, out var applied) || applied.group == null)
        {
            var group = go.GetComponent<CanvasGroup>();
            var added = group == null;
            if (added) group = go.AddComponent<CanvasGroup>();
            applied = new Applied
            {
                group = group,
                addedByUs = added,
                alpha = group.alpha,
                interactable = group.interactable,
                blocksRaycasts = group.blocksRaycasts
            };
            Changed[key] = applied;
        }

        // Set every frame: the game animates some of these groups itself.
        var alpha = editing ? FadedAlpha : 0f;
        if (applied.group.alpha != alpha) applied.group.alpha = alpha;
        if (applied.group.interactable) applied.group.interactable = false;
        if (applied.group.blocksRaycasts != editing) applied.group.blocksRaycasts = editing;
    }

    private static void Restore(string key)
    {
        if (!Changed.Remove(key, out var applied) || applied.group == null) return;

        if (applied.addedByUs)
        {
            Object.Destroy(applied.group);
        }
        else
        {
            applied.group.alpha = applied.alpha;
            applied.group.interactable = applied.interactable;
            applied.group.blocksRaycasts = applied.blocksRaycasts;
        }
    }
}
