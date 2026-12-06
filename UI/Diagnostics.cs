using System;
using System.IO;
using System.Linq;
using System.Text;
using BTD_Mod_Helper;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace MainMenuCleanup.UI;

/// <summary>
/// Writes what the mod sees of the main menu to UserData/MainMenuCleanup/layout.txt: once a few seconds after
/// the menu first shows each session (when it has settled), and again whenever "Log Main Menu Layout" is
/// pressed. It's a file rather than console output so it can be read or sent without copying from the console.
/// </summary>
internal static class Diagnostics
{
    private const int WriteAfterFrames = 240;

    private static int framesShowing;
    private static bool writtenThisMenu;
    private static bool writtenThisSession;
    private static bool requested;

    private static string FilePath => Path.Combine(MelonEnvironment.UserDataDirectory, "MainMenuCleanup", "layout.txt");

    internal static void Reset()
    {
        framesShowing = 0;
        writtenThisMenu = false;
    }

    /// <summary>
    /// The settings button: the main menu is closed while Mod Settings is open, so the file is written once
    /// you're back on it.
    /// </summary>
    internal static void Request()
    {
        requested = true;
        ModHelper.Msg<MainMenuCleanup>("The main menu layout will be written once you're back on the main menu.");
    }

    internal static void Update(MainMenu menu)
    {
        if (EditMode.Active || !menu.gameObject.activeInHierarchy) return;
        if (!requested && (writtenThisSession || writtenThisMenu)) return;
        if (++framesShowing < (requested ? 60 : WriteAfterFrames)) return;
        requested = false;
        writtenThisMenu = true;
        writtenThisSession = true;
        Write(menu);
    }

    internal static void Write(MainMenu menu)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Main Menu Cleanup {ModHelperData.Version} layout, {DateTime.Now}, screen {Screen.width}x{Screen.height}");
            sb.AppendLine("Hidden: " + string.Join(", ", HiddenStore.Keys));
            sb.AppendLine();
            sb.AppendLine(MenuLayout.Describe());
            sb.AppendLine();
            sb.AppendLine("Every button in the main menu (path, on/off, visible, center, size):");
            foreach (var selectable in menu.GetComponentsInChildren<Selectable>(true))
            {
                var rect = selectable.transform.TryCast<RectTransform>();
                if (rect == null) continue;
                Vector2 min = rect.TransformPoint(rect.rect.min);
                Vector2 max = rect.TransformPoint(rect.rect.max);
                var visible = selectable.GetComponentsInChildren<Graphic>().Any(MenuCleaner.IsDrawn);
                sb.AppendLine($"  {PathOf(selectable.transform, menu.transform)}  " +
                              $"{(selectable.gameObject.activeInHierarchy ? "on" : "off")}  " +
                              $"{(visible ? "visible" : "invisible")}  " +
                              $"center=({(min.x + max.x) / 2:0.##},{(min.y + max.y) / 2:0.##})  " +
                              $"size=({Mathf.Abs(max.x - min.x):0.##},{Mathf.Abs(max.y - min.y):0.##})");
            }
            sb.AppendLine();
            var playerInfo = menu.transform.Find("PlayerInfo");
            if (playerInfo != null)
            {
                sb.AppendLine("PlayerInfo, everything in it (on/off, graphic, takes clicks, center, size):");
                AppendTree(sb, playerInfo, 1);
                sb.AppendLine();
            }
            sb.AppendLine("Top-level menu objects:");
            for (var i = 0; i < menu.transform.childCount; i++)
            {
                var child = menu.transform.GetChild(i);
                sb.AppendLine($"  {child.name}{(child.gameObject.activeSelf ? "" : " (off)")}");
            }
            sb.AppendLine();
            sb.AppendLine(WorldHider.Describe());

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, sb.ToString());
            ModHelper.Msg<MainMenuCleanup>($"Wrote the main menu layout to {FilePath}");
        }
        catch (Exception e)
        {
            ModHelper.Warning<MainMenuCleanup>($"Couldn't write the layout file: {e}");
        }
    }

    private static void AppendTree(StringBuilder sb, Transform t, int depth)
    {
        for (var i = 0; i < t.childCount; i++)
        {
            var child = t.GetChild(i);
            var line = new string(' ', depth * 2) + child.name + (child.gameObject.activeSelf ? "" : " (off)");
            var graphic = child.GetComponent<Graphic>();
            if (graphic != null)
            {
                line += $"  {graphic.GetIl2CppType().Name} a={graphic.color.a:0.##}{(graphic.raycastTarget ? " clickable" : "")}";
            }
            if (child.GetComponent<Selectable>() != null) line += "  BUTTON";
            var rect = child.TryCast<RectTransform>();
            if (rect != null)
            {
                Vector2 min = rect.TransformPoint(rect.rect.min);
                Vector2 max = rect.TransformPoint(rect.rect.max);
                line += $"  center=({(min.x + max.x) / 2:0},{(min.y + max.y) / 2:0}) size=({Mathf.Abs(max.x - min.x):0},{Mathf.Abs(max.y - min.y):0})";
            }
            sb.AppendLine(line);
            if (depth < 6) AppendTree(sb, child, depth + 1);
        }
    }

    private static string PathOf(Transform t, Transform stop)
    {
        var path = t.name;
        for (var p = t.parent; p != null && p != stop; p = p.parent) path = p.name + "/" + path;
        return path;
    }
}
