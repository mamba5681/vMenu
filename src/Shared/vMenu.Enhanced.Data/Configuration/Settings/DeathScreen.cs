namespace vMenu.Enhanced.Data.Configuration.Settings;

// (Legacy) The death screen: a player who dies stays down, sees how long until they can respawn at a hospital or
// revive where they are, and staff can /adrev (revive) or /adres (respawn) them at any time.
public static class DeathScreen
{
    public static readonly BoolSetting Enabled = new("vMenu.Enhanced.Death.Enabled")
    {
        Description =
            "(Legacy) Turns on vMenu's death screen. A player who dies stays down with a timer: after RespawnSeconds they can "
            + "respawn at the nearest hospital, after ReviveSeconds they can get up where they are. Staff with "
            + "vMenu.Enhanced.Death.AdminRevive / AdminRespawn can use /adrev and /adres at any time. Needs spawnmanager's "
            + "auto spawn off (ND_Core turns it off after the first spawn).",
        Default = true,
    };

    public static readonly IntSetting RespawnSeconds = new("vMenu.Enhanced.Death.RespawnSeconds")
    {
        Description = "(Legacy) Seconds after dying before a player can respawn at a hospital.",
        Default = 120,
    };

    public static readonly IntSetting ReviveSeconds = new("vMenu.Enhanced.Death.ReviveSeconds")
    {
        Description = "(Legacy) Seconds after dying before a player can revive where they are.",
        Default = 180,
    };

    public static readonly StringSetting RespawnPoints = new("vMenu.Enhanced.Death.RespawnPoints")
    {
        Description =
            "(Legacy) Where a respawn puts a player: the nearest of these. Each point is x,y,z,heading; points are separated "
            + "by semicolons. The default is Pillbox Hill, Sandy Shores and Paleto Bay medical centres.",
        Default = "298.6,-584.5,43.3,70.0;1839.3,3672.9,34.3,210.0;-247.8,6331.1,32.4,225.0",
    };
}
