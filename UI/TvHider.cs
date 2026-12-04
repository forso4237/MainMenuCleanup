using System.Collections.Generic;
using Il2CppAssets.Scripts.Unity.UI_New.Main.WorldItems;
using UnityEngine;

namespace MainMenuCleanup.UI;

/// <summary>
/// Hides the animated series TV in the 3D main menu world. It lives in the world scene, not under the MainMenu
/// UI, and that scene can finish loading after the menu opens, so it is searched for until it's found.
/// The TV model is turned off, its script disabled (so it can't turn the model back on) and its click colliders
/// disabled (so an invisible TV can't still be clicked).
/// </summary>
internal static class TvHider
{
    private const int SearchEveryFrames = 30;

    private static AnimatedSeriesTV tv;
    private static GameObject model;
    private static readonly List<Collider> DisabledColliders = [];
    private static bool hiddenByUs;
    private static int framesUntilSearch;

    internal static void Reset()
    {
        tv = null;
        model = null;
        DisabledColliders.Clear();
        hiddenByUs = false;
        framesUntilSearch = 0;
    }

    internal static void Update()
    {
        if (tv == null)
        {
            if (!MainMenuCleanup.HideTv) return;
            if (framesUntilSearch-- > 0) return;
            framesUntilSearch = SearchEveryFrames;

            tv = Object.FindObjectOfType<AnimatedSeriesTV>();
            if (tv == null) return;
            model = tv.tvObject != null ? tv.tvObject : tv.gameObject;
            hiddenByUs = false;
            DisabledColliders.Clear();
        }

        if (MainMenuCleanup.HideTv)
        {
            if (model != null && model.activeSelf)
            {
                model.SetActive(false);
                hiddenByUs = true;
            }

            if (tv.enabled)
            {
                tv.enabled = false;
                hiddenByUs = true;
            }

            foreach (var collider in tv.GetComponents<Collider>())
            {
                if (!collider.enabled) continue;
                collider.enabled = false;
                DisabledColliders.Add(collider);
                hiddenByUs = true;
            }
        }
        else if (hiddenByUs)
        {
            if (model != null) model.SetActive(true);
            tv.enabled = true;
            foreach (var collider in DisabledColliders)
            {
                if (collider != null) collider.enabled = true;
            }
            DisabledColliders.Clear();
            hiddenByUs = false;
        }
    }

    internal static string Describe()
    {
        if (tv == null) return "TV: not found in the loaded scenes";
        var path = tv.name;
        for (var parent = tv.transform.parent; parent != null; parent = parent.parent)
        {
            path = parent.name + "/" + path;
        }
        return $"TV: {path} (model: {(model == null ? "none" : model.name)})";
    }
}
