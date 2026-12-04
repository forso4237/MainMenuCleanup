using HarmonyLib;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using MainMenuCleanup.UI;

namespace MainMenuCleanup.Patches.UI;

// Awake only remembers the menu. Hiding waits for OnMainMenu / Open, which run after Mod Helper
// has copied the Monkeys button into its own Mods button.
[HarmonyPatch(typeof(MainMenu), nameof(MainMenu.Awake))]
internal static class MainMenu_Awake
{
    [HarmonyPostfix]
    internal static void Postfix(MainMenu __instance)
    {
        MenuCleaner.SetMainMenu(__instance);
    }
}

[HarmonyPatch(typeof(MainMenu), nameof(MainMenu.Open))]
internal static class MainMenu_Open
{
    [HarmonyPostfix]
    internal static void Postfix(MainMenu __instance)
    {
        MenuCleaner.SetMainMenu(__instance);
        MenuCleaner.Refresh();
    }
}

[HarmonyPatch(typeof(MainMenu), nameof(MainMenu.ReOpen))]
internal static class MainMenu_ReOpen
{
    [HarmonyPostfix]
    internal static void Postfix(MainMenu __instance)
    {
        MenuCleaner.SetMainMenu(__instance);
        MenuCleaner.Refresh();
    }
}
