using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BTD_Mod_Helper;
using MelonLoader.Utils;

namespace MainMenuCleanup.UI;

/// <summary>
/// Which main menu elements are hidden, saved as one key per line in
/// UserData/MainMenuCleanup/hidden.txt. A key is the element's path under the MainMenu object
/// (e.g. "BottomButtonGroup/Monkeys"), or one of the special keys below for things found another way.
/// </summary>
internal static class HiddenStore
{
    internal const string EventPanelKey = "#EventPanel";
    internal const string TvKey = "#TV";
    internal const string QuestsKey = "#Quests";
    internal const string WorldPrefix = "#World/";
    internal const string UiPrefix = "#Ui/";

    /// <summary>What's hidden before the player has edited anything.</summary>
    private static readonly string[] Defaults =
    [
        EventPanelKey,
        "Store",
        "BottomButtonGroup/Knowledge",
        "BottomButtonGroup/Monkeys",
        TvKey
    ];

    private static HashSet<string> keys;

    private static string FilePath => Path.Combine(MelonEnvironment.UserDataDirectory, "MainMenuCleanup", "hidden.txt");

    internal static IReadOnlyCollection<string> Keys
    {
        get
        {
            Load();
            return keys;
        }
    }

    internal static bool Contains(string key)
    {
        Load();
        return keys.Contains(key);
    }

    internal static void Add(string key)
    {
        Load();
        if (keys.Add(key)) Save();
    }

    internal static void Remove(string key)
    {
        Load();
        if (keys.Remove(key)) Save();
    }

    internal static void Clear()
    {
        Load();
        keys.Clear();
        Save();
    }

    private static void Load()
    {
        if (keys != null) return;

        try
        {
            keys = File.Exists(FilePath)
                ? File.ReadAllLines(FilePath).Select(line => line.Trim()).Where(line => line.Length > 0).ToHashSet()
                : Defaults.ToHashSet();
        }
        catch (Exception e)
        {
            ModHelper.Warning<MainMenuCleanup>($"Couldn't read {FilePath}, using the defaults: {e.Message}");
            keys = Defaults.ToHashSet();
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, keys.OrderBy(key => key));
        }
        catch (Exception e)
        {
            ModHelper.Warning<MainMenuCleanup>($"Couldn't save {FilePath}: {e.Message}");
        }
    }
}
