using vMenu.Enhanced.MenuFramework;
using vMenu.Enhanced.Menus.Filmmaking;
using vMenu.Enhanced.Plugins;

namespace vMenu.Enhanced.Menus;


// San Andreas Roleplay: Staff Alerts (EasyAdmin is used instead), Prop Spawner and Cutscenes are left out, and
// Filmmaker sits inside Pictures & Recording (management and up only).
public static class MainMenuComposition
{
    public static IReadOnlyList<MenuDefinition> Definitions =>
    [
        new AdminMenu(),
        new OnlinePlayersMenu(),
        new PlayerMenu(),
        new VehiclesMenu(),
        new WorldMenu(),
        new TeleportMenu(),
        new RecordingMenu(),
        new DisplaySettingsMenu(),
        new MiscSettingsMenu(),
        new BullyMenu(),
        new DeveloperFeaturesMenu(),
        new PluginsMenu(),
        new AboutMenu(),
    ];
}
