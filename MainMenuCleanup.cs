global using BTD_Mod_Helper.Extensions;
using MelonLoader;
using BTD_Mod_Helper;
using BTD_Mod_Helper.Api.Enums;
using BTD_Mod_Helper.Api.ModOptions;
using MainMenuCleanup;
using MainMenuCleanup.UI;

[assembly: MelonInfo(typeof(MainMenuCleanup.MainMenuCleanup), ModHelperData.Name, ModHelperData.Version, ModHelperData.RepoOwner)]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6")]
[assembly: MelonGame("Ninja Kiwi", "BloonsTD6-Epic")]

namespace MainMenuCleanup;

public class MainMenuCleanup : BloonsTD6Mod
{
    public static readonly ModSettingBool HideRightSidebar = new(true)
    {
        displayName = "Hide Right Sidebar",
        description = "Removes the event sidebar on the right of the main menu (Races, Odyssey, Boss, Contested Territory, collection events...).",
        icon = VanillaSprites.OdysseyEventBtn,
        onValueChanged = _ => MenuCleaner.Refresh()
    };

    public static readonly ModSettingBool HideShop = new(true)
    {
        displayName = "Hide Shop",
        description = "Removes the Store button from the main menu.",
        icon = VanillaSprites.StoreBtn,
        onValueChanged = _ => MenuCleaner.Refresh()
    };

    public static readonly ModSettingBool HideMonkeyKnowledge = new(true)
    {
        displayName = "Hide Monkey Knowledge",
        description = "Removes the Monkey Knowledge button from the bottom of the main menu.",
        icon = VanillaSprites.HomeMonkeyKnowledgeBtn,
        onValueChanged = _ => MenuCleaner.Refresh()
    };

    public static readonly ModSettingBool HideMonkeys = new(true)
    {
        displayName = "Hide Monkeys",
        description = "Removes the Monkeys button from the bottom of the main menu.",
        icon = VanillaSprites.MonkeysBtn,
        onValueChanged = _ => MenuCleaner.Refresh()
    };

    public static readonly ModSettingBool HideTv = new(true)
    {
        displayName = "Hide TV",
        description = "Removes the animated series TV from the 3D main menu world.",
        onValueChanged = _ => MenuCleaner.Refresh()
    };

    public static readonly ModSettingBool ReorganizeButtons = new(true)
    {
        displayName = "Reorganize Buttons",
        description = "Moves Mods into Monkey Knowledge's old spot, spaces Heroes, Legends, Play, Play Social and Powers evenly before it, and moves the Trophy Store straight up into the Store's row while the Store is hidden.",
        icon = VanillaSprites.TrophyStoreBtn
    };

    public static readonly ModSettingButton LogMainMenuLayout = new(MenuCleaner.LogLayout)
    {
        displayName = "Log Main Menu Layout",
        description = "Prints the main menu's UI objects to the MelonLoader console. Use it if something you wanted gone is still showing.",
        buttonText = "Log"
    };

    public override void OnApplicationStart()
    {
        ModHelper.Msg<MainMenuCleanup>("MainMenuCleanup loaded!");
    }

    // Mod Helper calls this after it builds its Mods button, which is copied from the Monkeys button,
    // so hiding Monkeys here can't leave the Mods button hidden too.
    public override void OnMainMenu()
    {
        MenuCleaner.Refresh();
    }

    // The game turns some of these back on by itself (store/SKU refreshes, unlock checks),
    // so keep them off for as long as the main menu exists.
    public override void OnUpdate()
    {
        MenuCleaner.Enforce();
    }
}
