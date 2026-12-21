using System.Globalization;

using CitizenFX.Core;
using CitizenFX.Core.Native;

using vMenu.Enhanced.BrokenNatives.Server;
using vMenu.Enhanced.Configuration.Server;
using vMenu.Enhanced.Data.Deaths;
using vMenu.Enhanced.Logging;
using vMenu.Enhanced.Permissions.Server;

using vMenu.Legacy.Hosting;

using DeathSettings = vMenu.Enhanced.Data.Configuration.Settings.DeathScreen;

namespace vMenu.Enhanced.Actions.Server.Handlers;

// The death screen's server half. The client draws the timer and asks to get up; the server keeps its own clock of
// when each player died, so a modded client can't skip the wait through vMenu, and it runs /adrev and /adres.
// death_bridge.lua keeps ND_Core's "dead" metadata in step, and puts a character who logged off dead back down.
public static class DeathSystem
{
    // Senior Moderator and up in permissions.cfg, and only while on staff duty (see StaffRole)...
    public const string RevivePermission = "vMenu.Enhanced.Death.AdminRevive";

    public const string RespawnPermission = "vMenu.Enhanced.Death.AdminRespawn";

    // ...except for whoever has this (management and up), who may use them at any time.
    public const string AnytimePermission = "vMenu.Enhanced.Death.Anytime";

    // The duty role mamba_duty_sync sends for the Staff Team ("staff,mod").
    private const string StaffRole = "staff";

    private const string ReviveCommand = "adrev";

    private const string RespawnCommand = "adres";

    private const string DroppedEvent = "playerDropped";

    // The client's timer and the server's can be a little apart.
    private const int SlackMs = 2000;

    // When each dead player died, by the server's game timer.
    private static readonly Dictionary<int, int> DiedAt = [];

    private static bool _registered;

    private static bool Enabled => ServerConfig.Value(DeathSettings.Enabled);

    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;

        Script.EventHandlers[DeathScreenEvents.Died] += new Action<Player>(OnDied);
        Script.EventHandlers[DeathScreenEvents.Request] += new Action<Player, bool>(OnRequest);
        Script.EventHandlers[DroppedEvent] += new Action<string, string?>(OnPlayerDropped);

        // Local event, so only a server resource (death_bridge.lua) can raise it.
        Script.EventHandlers[DeathScreenEvents.LoadedDead] += new Action<string, object, object>(
            ([FromSource] string from, object serverId, object seconds) =>
            {
                if (!Script.IsFromPlayer(from))
                {
                    OnLoadedDead(ToInt(serverId), ToInt(seconds));
                }
            });

        API.RegisterCommand(ReviveCommand, new Action<int, List<object>, string>((source, _, raw) => OnStaffCommand(source, raw, respawn: false)), false);
        API.RegisterCommand(RespawnCommand, new Action<int, List<object>, string>((source, _, raw) => OnStaffCommand(source, raw, respawn: true)), false);
    }

    private static void OnDied([FromSource] Player source)
    {
        if (!Enabled)
        {
            return;
        }

        var serverId = source.ServerId();
        var now = Now();

        // The client reports each death once. A repeat within a few seconds is the same death; anything later is a new
        // one (the player may have been revived by another script in between), so the clock starts again.
        if (DiedAt.TryGetValue(serverId, out var at) && now - at < 5000)
        {
            return;
        }

        DiedAt[serverId] = now;
    }

    // The player's own respawn or revive, once their time is up.
    private static void OnRequest([FromSource] Player source, bool respawn)
    {
        if (!Enabled)
        {
            return;
        }

        var serverId = source.ServerId();

        if (!DiedAt.TryGetValue(serverId, out var diedAt))
        {
            return;
        }

        var waitMs = Math.Max(0, respawn ? ServerConfig.Value(DeathSettings.RespawnSeconds) : ServerConfig.Value(DeathSettings.ReviveSeconds)) * 1000;

        if (Now() - diedAt + SlackMs < waitMs)
        {
            Log.Debug($"[Death] {source.Name} ({serverId}) asked to {(respawn ? "respawn" : "revive")} too early.");
            return;
        }

        GetUp(serverId, respawn);

        Log.Info($"[Death] {source.Name} ({serverId}) {(respawn ? "respawned at a hospital" : "revived")}.");
    }

    // /adrev [id] and /adres [id], for staff with the permission who are on staff duty (management and up: any time).
    // No id means yourself. Works on a living player too (a heal, or a trip to hospital).
    private static void OnStaffCommand(int source, string raw, bool respawn)
    {
        var command = respawn ? RespawnCommand : ReviveCommand;

        if (source != 0 && !ServerPermissions.IsPlayerAllowed(Targets.Id(source), respawn ? RespawnPermission : RevivePermission))
        {
            Reply(source, $"You don't have permission to use /{command}.");
            return;
        }

        if (source != 0
            && !DutyGate.IsOnDutyAs(source, StaffRole)
            && !ServerPermissions.IsPlayerAllowed(Targets.Id(source), AnytimePermission))
        {
            Reply(source, $"You must be on staff duty to use /{command} (/duty staff).");
            return;
        }

        var args = (raw ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var target = args.Length > 1 && int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : source;

        if (target <= 0 || !API.DoesPlayerExist(Targets.Id(target)))
        {
            Reply(source, $"Usage: /{command} [server id]");
            return;
        }

        GetUp(target, respawn);

        var who = source == 0 ? "The console" : $"{Name(source)} ({source})";

        Reply(source, $"{(respawn ? "Respawned" : "Revived")} {Name(target)} ({target}).");
        Log.Info($"[Death] {who} used /{command} on {Name(target)} ({target}).");
    }

    private static void GetUp(int serverId, bool respawn)
    {
        DiedAt.Remove(serverId);

        Script.TriggerClientEvent(serverId, DeathScreenEvents.Apply, respawn);

        // death_bridge.lua clears ND_Core's dead flag.
        NativeFixer.EmitLocal(DeathScreenEvents.Alive, serverId);
    }

    // A character who logged off dead: down again, with the time they already waited counted.
    private static void OnLoadedDead(int serverId, int secondsDead)
    {
        if (!Enabled || serverId <= 0 || !API.DoesPlayerExist(Targets.Id(serverId)))
        {
            return;
        }

        var seconds = Math.Max(0, secondsDead);

        DiedAt[serverId] = Now() - (int)Math.Min(int.MaxValue / 2L, seconds * 1000L);

        Script.TriggerClientEvent(serverId, DeathScreenEvents.Restore, seconds);

        Log.Info($"[Death] {Name(serverId)} ({serverId}) loaded a character who was dead {seconds}s ago: down again.");
    }

    private static void OnPlayerDropped([FromSource] string sourceString, string? reason = null)
    {
        if (Script.IsFromPlayer(sourceString))
        {
            return;
        }

        var source = Script.SourceId(sourceString);

        if (source > 0)
        {
            DiedAt.Remove(source);
        }
    }

    private static void Reply(int source, string message)
    {
        if (source == 0)
        {
            Log.Info("[Death] " + message);
            return;
        }

        Script.TriggerClientEvent(source, "chat:addMessage", new Dictionary<string, object>
        {
            ["args"] = new[] { "^1Staff", message },
        });
    }

    private static string Name(int serverId)
    {
        var name = API.GetPlayerName(Targets.Id(serverId));

        return string.IsNullOrWhiteSpace(name) ? $"#{serverId}" : name;
    }

    private static int Now() => NativeFixer.GetGameTimer();

    private static int ToInt(object? value)
    {
        try
        {
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
