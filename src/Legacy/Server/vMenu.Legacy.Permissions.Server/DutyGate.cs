using System.Globalization;

using CitizenFX.Core;
using CitizenFX.Core.Native;

using vMenu.Legacy.Hosting;

namespace vMenu.Enhanced.Permissions.Server;

// Duty-gated permissions. A role's permissions are granted to group.duty_<role> and only count for a
// player who holds vMenu.Enhanced.Duty.<role> and is on duty right now. Nothing is added to the ACE
// tables: the group is asked directly with IsPrincipalAceAllowed, so nothing needs cleaning up when a
// player leaves or vMenu restarts. Duty state comes only from a server event, never from the client,
// so it cannot be spoofed.
public static class DutyGate
{
    public const string RolePermissionPrefix = "vMenu.Enhanced.Duty.";

    public const string GroupPrefix = "group.duty_";

    // The roles each on-duty player clocked on as. A null set means every role (no role was given).
    private static readonly Dictionary<int, HashSet<string>?> OnDuty = [];

    private static Func<string> _roles = static () => string.Empty;

    private static string _parsedFrom = string.Empty;

    private static string[] _parsed = [];

    // Handed in rather than read here, because the configuration module cannot be referenced from this one.
    public static void SourceRoles(Func<string> roles) => _roles = roles;

    public static bool Enabled => Roles.Length > 0;

    public static bool IsOnDuty(int serverId) => OnDuty.ContainsKey(serverId);

    // Raised with the server id whenever a player clocks on, off, or changes the roles they are on as.
    public static event Action<int>? Changed;

    // True when the player is on duty as this role. Somebody clocked on with no roles counts as every role.
    // Unlike ActiveGroups this does not need the role to be listed in Duty.Roles or the player to hold its ace:
    // the duty script already decided who may clock on.
    public static bool IsOnDutyAs(int serverId, string role) =>
        OnDuty.TryGetValue(serverId, out var clockedOnAs)
        && (clockedOnAs is null || clockedOnAs.Contains(role.Trim()));

    // roles is a comma separated list of the roles the player clocked on as, for example "police" or
    // "staff,mod". Left empty it means every role. Going on duty replaces the previous roles; going off
    // duty clears them all. Returns true when the player's state actually changed.
    public static bool SetOnDuty(int serverId, bool onDuty, string? roles = null)
    {
        if (!onDuty)
        {
            return Raise(serverId, OnDuty.Remove(serverId));
        }

        var wanted = ParseRoles(roles);
        HashSet<string>? set = wanted.Length == 0 ? null : new HashSet<string>(wanted, StringComparer.Ordinal);

        if (OnDuty.TryGetValue(serverId, out var current)
            && (current is null ? set is null : set is not null && current.SetEquals(set)))
        {
            return false;
        }

        OnDuty[serverId] = set;

        return Raise(serverId, true);
    }

    public static void Forget(int serverId) => Raise(serverId, OnDuty.Remove(serverId));

    private static bool Raise(int serverId, bool changed)
    {
        if (changed)
        {
            Changed?.Invoke(serverId);
        }

        return changed;
    }

    // The duty groups whose permissions the player borrows right now. Empty for anyone off duty.
    public static string[] ActiveGroups(string source)
    {
        var roles = Roles;

        if (roles.Length == 0
            || !int.TryParse(source, NumberStyles.Integer, CultureInfo.InvariantCulture, out var serverId)
            || !OnDuty.TryGetValue(serverId, out var clockedOnAs))
        {
            return [];
        }

        var groups = new List<string>(roles.Length);

        foreach (var role in roles)
        {
            if ((clockedOnAs is null || clockedOnAs.Contains(role)) && API.IsPlayerAceAllowed(source, RolePermissionPrefix + role))
            {
                groups.Add(GroupPrefix + role);
            }
        }

        return [.. groups];
    }

    public static bool AnyAllows(string[] groups, string ace)
    {
        foreach (var group in groups)
        {
            if (API.IsPrincipalAceAllowed(group, ace))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] Roles
    {
        get
        {
            var raw = _roles() ?? string.Empty;

            if (!string.Equals(raw, _parsedFrom, StringComparison.Ordinal))
            {
                _parsedFrom = raw;
                _parsed = ParseRoles(raw);
            }

            return _parsed;
        }
    }

    private static string[] ParseRoles(string? raw) =>
        (raw ?? string.Empty)
            .Split(',')
            .Select(static role => role.Trim())
            .Where(IsValidRole)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static bool IsValidRole(string role) =>
        role.Length is > 0 and <= 32 && role.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}
