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
    public static readonly ModSettingBool ShowEditButton = new(true)
    {
        displayName = "Show Edit Menu Button",
        description = "Shows the Edit Menu button above Mods. Click it, then click anything on the main menu to remove it (or click a faded one to bring it back). Turn this off once your menu is how you like it.",
        icon = VanillaSprites.MapEditorBtn
    };

    public static readonly ModSettingBool ReorganizeButtons = new(true)
    {
        displayName = "Reorganize Buttons",
        description = "Spaces the bottom buttons that are left evenly across the row (Mods takes Monkey Knowledge's spot when that's removed), and moves the Trophy Store up into the Store's row when the Store is removed.",
        icon = VanillaSprites.TrophyStoreBtn
    };

    public static readonly ModSettingBool KeepPlayCentered = new(true)
    {
        displayName = "Keep Play Centered",
        description = "When the bottom buttons are reorganized, Play stays in the middle of the screen and the other buttons line up on either side of it, instead of the whole row being centered.",
        icon = VanillaSprites.HomePlayBtn
    };

    public static readonly ModSettingBool DisableEasterEggs = new(false)
    {
        displayName = "Disable Easter Eggs",
        description = "Stops the main menu world's little click reactions: things that just play an animation, sound or effect when you click them. Things that open something (daily chest, quests, TV, events) still work.",
        icon = VanillaSprites.GooglyEyesIcon
    };

    public static readonly ModSettingButton ResetMainMenu = new(MenuCleaner.ShowAll)
    {
        displayName = "Reset Main Menu",
        description = "Brings back everything this mod removed.",
        buttonText = "Reset",
        buttonSprite = VanillaSprites.RedBtnLong
    };

    public static readonly ModSettingButton LogMainMenuLayout = new(MenuCleaner.LogLayout)
    {
        displayName = "Log Main Menu Layout",
        description = "Writes what the mod sees of the main menu to UserData/MainMenuCleanup/layout.txt (it also does this once each time you start the game). Send that file if something won't remove or move properly.",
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

    // The game turns some elements back on by itself (store/SKU refreshes, unlock checks),
    // so keep them off for as long as the main menu exists.
    public override void OnUpdate()
    {
        MenuCleaner.Enforce();
    }
}
