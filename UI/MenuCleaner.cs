using System;
using System.Text;
using BTD_Mod_Helper;
using BTD_Mod_Helper.Api.ModOptions;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Main.EventPanel;
using UnityEngine;

namespace MainMenuCleanup.UI;

/// <summary>
/// Hides parts of the main menu. Objects are turned off (SetActive false), never destroyed: the game keeps
/// references to them and would throw if they were gone. Turning a setting off puts back only what this mod hid.
/// </summary>
internal static class MenuCleaner
{
    private sealed class Target
    {
        public readonly string name;
        public readonly ModSettingBool setting;
        public readonly Func<MainMenu, GameObject> find;
        public GameObject gameObject;
        public bool hiddenByUs;

        public Target(string name, ModSettingBool setting, Func<MainMenu, GameObject> find)
        {
            this.name = name;
            this.setting = setting;
            this.find = find;
        }
    }

    private static readonly Target[] Targets =
    [
        new("Right sidebar", MainMenuCleanup.HideRightSidebar, FindRightSidebar),
        new("Store", MainMenuCleanup.HideShop,
            menu => FindChild(menu, "Store") ?? ObjectOf(menu.storeBtn)),
        new("Monkey Knowledge", MainMenuCleanup.HideMonkeyKnowledge,
            menu => FindChild(menu, "BottomButtonGroup/Knowledge") ?? ObjectOf(menu.knowledgeBtn)),
        new("Monkeys", MainMenuCleanup.HideMonkeys,
            menu => FindChild(menu, "BottomButtonGroup/Monkeys") ?? ObjectOf(menu.monkeysBtn))
    ];

    private static MainMenu mainMenu;

    /// <summary>Remembers the main menu so the targets can be found again after it reloads.</summary>
    internal static void SetMainMenu(MainMenu menu)
    {
        if (menu == null) return;
        if (mainMenu == null || mainMenu.Pointer != menu.Pointer)
        {
            mainMenu = menu;
            MenuLayout.Reset();
            TvHider.Reset();
            foreach (var target in Targets)
            {
                target.gameObject = null;
                target.hiddenByUs = false;
            }
        }
    }

    /// <summary>Finds every target and applies the settings now.</summary>
    internal static void Refresh()
    {
        if (mainMenu == null) return;

        foreach (var target in Targets)
        {
            if (target.gameObject == null)
            {
                target.gameObject = target.find(mainMenu);
                if (target.gameObject == null)
                {
                    ModHelper.Warning<MainMenuCleanup>(
                        $"Couldn't find the {target.name} on the main menu. Use \"Log Main Menu Layout\" in the mod settings and send the log.");
                    continue;
                }
            }

            Apply(target);
        }
    }

    /// <summary>
    /// Cheap per-frame check: switches a target back off if the game re-enabled it, keeps the buttons laid out
    /// and keeps the TV hidden.
    /// </summary>
    internal static void Enforce()
    {
        if (mainMenu == null) return;

        // Hiding first, so the layout below already knows which buttons are showing.

        foreach (var target in Targets)
        {
            if (target.setting && target.gameObject != null && target.gameObject.activeSelf)
            {
                Apply(target);
            }
        }

        MenuLayout.Update(mainMenu);
        TvHider.Update();
    }

    private static void Apply(Target target)
    {
        var go = target.gameObject;
        if (go == null) return;

        if (target.setting)
        {
            if (go.activeSelf)
            {
                go.SetActive(false);
                target.hiddenByUs = true;
            }
        }
        else if (target.hiddenByUs)
        {
            go.SetActive(true);
            target.hiddenByUs = false;
        }
    }

    private static GameObject FindRightSidebar(MainMenu menu)
    {
        // The event panel (Race / Odyssey / Boss / CT / collection event icons) is the right-hand column.
        var panel = menu.GetComponentInChildren<MainMenuEventPanel>(true);
        return panel == null ? null : panel.gameObject;
    }

    private static GameObject FindChild(MainMenu menu, string path)
    {
        var child = menu.transform.Find(path);
        return child == null ? null : child.gameObject;
    }

    private static GameObject ObjectOf(Component component) => component == null ? null : component.gameObject;

    /// <summary>Prints the main menu hierarchy (3 levels) with active state and position.</summary>
    internal static void LogLayout()
    {
        if (mainMenu == null)
        {
            ModHelper.Warning<MainMenuCleanup>("Open the main menu once before logging its layout.");
            return;
        }

        var sb = new StringBuilder("Main menu layout:\n");
        AppendChildren(sb, mainMenu.transform, 0, 3);
        sb.Append(TvHider.Describe()).Append('\n');
        ModHelper.Msg<MainMenuCleanup>(sb.ToString());
    }

    private static void AppendChildren(StringBuilder sb, Transform parent, int depth, int maxDepth)
    {
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            sb.Append(' ', depth * 2).Append(child.name);
            sb.Append(child.gameObject.activeSelf ? "" : " (off)");

            var rect = child.TryCast<RectTransform>();
            if (rect != null)
            {
                sb.Append($"  pos=({rect.anchoredPosition.x:0},{rect.anchoredPosition.y:0})");
            }

            sb.Append('\n');
            if (depth + 1 < maxDepth)
            {
                AppendChildren(sb, child, depth + 1, maxDepth);
            }
        }
    }
}
