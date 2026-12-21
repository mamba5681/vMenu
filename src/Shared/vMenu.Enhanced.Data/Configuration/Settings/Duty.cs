namespace vMenu.Enhanced.Data.Configuration.Settings;

public static class Duty
{
    public static readonly StringSetting Roles = new("vMenu.Enhanced.Duty.Roles")
    {
        Description =
            "Comma separated duty roles, for example 'police,staff'. Leave empty to turn duty checks off. "
            + "For each role, players with the 'vMenu.Enhanced.Duty.<role>' permission get everything granted to "
            + "'group.duty_<role>', but only while a duty script has marked them on duty with the server event "
            + "'vMenu.Enhanced:Duty:Set' (serverId, onDuty, roles), where roles is the comma separated roles they clocked on as, "
            + "for example 'police' or 'staff,mod' (leave it out for every role). Anything granted to a player's own groups is not affected, "
            + "so give always-on permissions (owners, management) to their normal groups. Uses 'set', not 'setr'.",
        Default = "",
        ServerOnly = true,
    };
}
