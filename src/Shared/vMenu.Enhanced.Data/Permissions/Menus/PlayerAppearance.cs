namespace vMenu.Enhanced.Data.Permissions.Menus;

// Changing the clothes and props on the ped the player is already wearing. Changing which ped that
// is lives in PedModels.
[PermissionCategory]
public static class PlayerAppearance
{
    public const string All = "vMenu.Enhanced.Menus.PlayerAppearance.All";

    public const string Menu = "vMenu.Enhanced.Menus.PlayerAppearance.Menu";

    public const string Customize = "vMenu.Enhanced.Menus.PlayerAppearance.Customize";

    public const string WalkingStyle = "vMenu.Enhanced.Menus.PlayerAppearance.WalkingStyle";

    public const string IlluminatedClothing = "vMenu.Enhanced.Menus.PlayerAppearance.IlluminatedClothing";

    // The rows that change who the character is rather than what they wear: the head and hair slots,
    // plus Random Outfit and Reset, which rewrite those slots too. Meant for staff, so a roleplayer
    // cannot drop their identity mid chase. Customize on its own is clothes and props only.
    public const string Identity = "vMenu.Enhanced.Menus.PlayerAppearance.Identity";

    // The player's own outfits, kept on their machine. Wearing one only ever changes clothes and props.
    public const string SavedOutfits = "vMenu.Enhanced.Menus.PlayerAppearance.SavedOutfits";

    // Flipping a helmet visor deliberately has no permission of its own. It changes nothing but the
    // player's own hat, so it is open to anybody this server gave any vMenu access to at all. See
    // ClientPermissions.HasAnyPermission.
}
