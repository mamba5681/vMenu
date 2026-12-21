using System.Globalization;

using CitizenFX.Core;
using CitizenFX.Core.Native;

using vMenu.Legacy.Hosting;

using vMenu.Enhanced.Data.Permissions;
using vMenu.Enhanced.Logging;
using vMenu.Enhanced.Players.Server;

namespace vMenu.Enhanced.Permissions.Server;

// vmenu_check_permissions <id>: what vMenu sees for one player. Works when the server runs
// with the production console, where test_ace and list_principals are switched off.
public static class PermissionsCheck
{
    public const string Command = "vmenu_check_permissions";

    private static readonly string[] Probes =
    [
        Global.Everything,
        "vMenu.Enhanced.Menus.OnlinePlayers.Menu",
        "vMenu.Enhanced.Menus.TeleportMenu.Menu",
        "vMenu.Enhanced.Menus.Filmmaker.Menu",
        "vMenu.Enhanced.Menus.Admin.Menu",
        Global.NoClip,
        Global.Staff,
    ];

    private static readonly string[] Groups = ["group.Owner", "group.CoOwner", "group.management"];

    public static void Run(string? argument)
    {
        if (!int.TryParse((argument ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var serverId))
        {
            Log.Info($"[Permissions] Usage: {Command} <server id>");
            return;
        }

        var source = serverId.ToString(CultureInfo.InvariantCulture);

        if (!API.DoesPlayerExist(source))
        {
            Log.Error($"[Permissions] Nobody on this server has id {serverId}.");
            return;
        }

        Log.Info($"[Permissions] {API.GetPlayerName(source)} (#{serverId}), discord: {PlayerIdentifiers.Discord(source) ?? "not linked"}");
        Log.Info($"[Permissions]   on duty: {(DutyGate.IsOnDuty(serverId) ? "yes" : "no")}, duty groups active: {string.Join(", ", DutyGate.ActiveGroups(source).DefaultIfEmpty("none"))}");

        foreach (var permission in Probes)
        {
            Log.Info($"[Permissions]   {(ServerPermissions.IsPlayerAllowed(source, permission) ? "ALLOWED" : "denied ")}  {permission}");
        }

        // Whether permissions.cfg reached each group at all, independent of who is in it.
        foreach (var group in Groups)
        {
            var allowed = API.IsPrincipalAceAllowed(group, "vMenu.Enhanced.Menus.OnlinePlayers.Menu");
            Log.Info($"[Permissions]   {group} has Online Players: {(allowed ? "yes" : "no")}");
        }

        var granted = ServerPermissions.GetGrantedPermissions(source);
        Log.Info($"[Permissions]   {granted.Length} permission(s) granted: {string.Join(", ", granted)}");
    }
}
