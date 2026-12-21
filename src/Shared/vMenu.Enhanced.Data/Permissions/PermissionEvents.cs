namespace vMenu.Enhanced.Data.Permissions;

// Network events used to sync permissions from the server to a client.
public static class PermissionEvents
{

    public const string Request = "vMenu.Enhanced:Permissions:Request";

    public const string Set = "vMenu.Enhanced:Permissions:Set";

    public const string Refresh = "vMenu.Enhanced:Permissions:Refresh";

    // Sent by the client each time the main menu opens. The server answers only when something changed.
    public const string Recheck = "vMenu.Enhanced:Permissions:Recheck";

    // Server only. A duty script raises it with (serverId, onDuty, roles) whenever a player clocks on or off.
    public const string DutySet = "vMenu.Enhanced:Duty:Set";
}
