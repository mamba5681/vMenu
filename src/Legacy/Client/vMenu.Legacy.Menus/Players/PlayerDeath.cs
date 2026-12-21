using System.Globalization;

using CitizenFX.Core;
using CitizenFX.Core.Native;

using vMenu.Enhanced.Configuration;
using vMenu.Enhanced.Data.Deaths;
using vMenu.Enhanced.Data.Ticks;
using vMenu.Enhanced.Localization;
using vMenu.Enhanced.MenuFramework;
using vMenu.Enhanced.Ticks;

using vMenu.Legacy.Hosting;

using vMenu.Enhanced.BrokenNatives;

using DeathSettings = vMenu.Enhanced.Data.Configuration.Settings.DeathScreen;

namespace vMenu.Enhanced.Menus.Players;

// The death screen's client half. A player who dies stays down and sees two timers: respawn at the nearest hospital
// (RespawnSeconds, E) and revive where they are (ReviveSeconds, G). This client only asks; the server keeps the real
// clock and sends Apply when it agrees, or when staff use /adrev or /adres.
public static class PlayerDeath
{
    private const int RespawnControl = 38; // E

    private const int ReviveControl = 47; // G

    private const int RequestGapMs = 2000;

    private const int FadeMs = 600;

    private static bool _registered;

    private static bool _dead;

    private static int _diedAt;

    private static int _lastRequestAt;

    // Set by Restore: the next death is one we caused, with the time already waited, so it is not reported again.
    private static bool _restoring;

    private static bool _gettingUp;

    private static bool Enabled => ClientConfig.Value(DeathSettings.Enabled);

    public static void Initialize()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;

        var tick = TickRegistry.Register("Death.Screen", Frame, TickRate.PerFrame, () => Enabled, onStopped: () => _dead = false);

        ClientConfig.AddEventListenerFor([DeathSettings.Enabled], tick.Reevaluate);

        Script.EventHandlers[DeathScreenEvents.Apply] += new Action<bool>(respawn => _ = GetUpAsync(respawn));
        Script.EventHandlers[DeathScreenEvents.Restore] += new Action<int>(seconds => _ = RestoreAsync(seconds));
    }

    private static void Frame()
    {
        var ped = API.PlayerPedId();

        if (ped == 0 || _gettingUp)
        {
            return;
        }

        var dead = NativeFixer.IsEntityDead(ped, false);
        var now = API.GetGameTimer();

        if (dead && !_dead)
        {
            _dead = true;

            if (_restoring)
            {
                _restoring = false;
            }
            else
            {
                _diedAt = now;
                BaseScript.TriggerServerEvent(DeathScreenEvents.Died);
            }
        }
        else if (!dead && _dead)
        {
            // Brought back by something else (another script, a medic).
            _dead = false;
        }

        if (!_dead)
        {
            return;
        }

        var elapsed = now - _diedAt;
        var respawnLeft = (Math.Max(0, ClientConfig.Value(DeathSettings.RespawnSeconds)) * 1000) - elapsed;
        var reviveLeft = (Math.Max(0, ClientConfig.Value(DeathSettings.ReviveSeconds)) * 1000) - elapsed;

        Hud.DrawText(Text(Loc.DeathScreen.Title), 0.5f, 0.76f, 0.75f, Hud.TextAlignment.Center, 4);

        Hud.DrawText(
            respawnLeft > 0 ? Text(Loc.DeathScreen.RespawnWait, Clock(respawnLeft)) : Text(Loc.DeathScreen.RespawnReady),
            0.5f,
            0.82f,
            0.45f,
            Hud.TextAlignment.Center);

        Hud.DrawText(
            reviveLeft > 0 ? Text(Loc.DeathScreen.ReviveWait, Clock(reviveLeft)) : Text(Loc.DeathScreen.ReviveReady),
            0.5f,
            0.86f,
            0.45f,
            Hud.TextAlignment.Center);

        if (now - _lastRequestAt < RequestGapMs)
        {
            return;
        }

        if (respawnLeft <= 0 && Pressed(RespawnControl))
        {
            _lastRequestAt = now;
            BaseScript.TriggerServerEvent(DeathScreenEvents.Request, true);
        }
        else if (reviveLeft <= 0 && Pressed(ReviveControl))
        {
            _lastRequestAt = now;
            BaseScript.TriggerServerEvent(DeathScreenEvents.Request, false);
        }
    }

    // Dead players have most controls disabled by the game, so both kinds are checked.
    private static bool Pressed(int control) =>
        API.IsControlJustPressed(0, control) || API.IsDisabledControlJustPressed(0, control);

    private static string Clock(int ms)
    {
        var total = (ms + 999) / 1000;

        return $"{total / 60}:{(total % 60).ToString("00", CultureInfo.InvariantCulture)}";
    }

    private static string Text(string key) => MenuText.Key(key).Resolve(Localizer.Current);

    private static string Text(string key, string time) =>
        MenuText.Key(key, ("time", MenuText.Literal(time))).Resolve(Localizer.Current);

    // Revive where the player lies (keeping their vehicle seat), or respawn at the nearest hospital.
    private static async Task GetUpAsync(bool respawn)
    {
        if (_gettingUp)
        {
            return;
        }

        _gettingUp = true;

        try
        {
            var oldPed = API.PlayerPedId();
            var position = API.GetEntityCoords(oldPed, true);
            var heading = API.GetEntityHeading(oldPed);
            var vehicle = respawn ? 0 : API.GetVehiclePedIsIn(oldPed, false);
            var seat = vehicle != 0 ? SeatOf(oldPed, vehicle) : -1;

            if (respawn)
            {
                API.DoScreenFadeOut(FadeMs);
                await BaseScript.Delay(FadeMs);

                var point = NearestRespawnPoint(position);
                position = new Vector3(point.X, point.Y, point.Z);
                heading = point.H;
            }

            API.NetworkResurrectLocalPlayer(position.X, position.Y, position.Z, heading, true, false);

            var ped = API.PlayerPedId();

            if (oldPed != ped && API.DoesEntityExist(oldPed))
            {
                var doomed = oldPed;
                API.DeleteEntity(ref doomed);
            }

            API.SetEntityHealth(ped, API.GetEntityMaxHealth(ped));
            API.ClearPedBloodDamage(ped);
            API.ClearPedTasksImmediately(ped);
            API.SetEntityInvincible(ped, false);
            API.FreezeEntityPosition(ped, false);
            API.SetEntityVisible(ped, true, false);

            if (vehicle != 0 && API.DoesEntityExist(vehicle))
            {
                API.SetPedIntoVehicle(ped, vehicle, seat);
            }

            if (respawn)
            {
                API.SetEntityCoordsNoOffset(ped, position.X, position.Y, position.Z, false, false, false);
                API.SetEntityHeading(ped, heading);
                await BaseScript.Delay(250);
                API.DoScreenFadeIn(FadeMs);
            }

            _dead = false;
            _restoring = false;

            Notifications.Info(MenuText.Key(respawn ? Loc.DeathScreen.Respawned : Loc.DeathScreen.Revived));
        }
        finally
        {
            _gettingUp = false;
        }
    }

    // A character who logged off dead was loaded: put them down again with the time they already waited.
    private static async Task RestoreAsync(int seconds)
    {
        // Give the character's spawn a moment to finish placing the ped.
        await BaseScript.Delay(1500);

        var ped = API.PlayerPedId();

        if (ped == 0)
        {
            return;
        }

        _diedAt = API.GetGameTimer() - (int)Math.Min(int.MaxValue / 2L, Math.Max(0, seconds) * 1000L);

        if (NativeFixer.IsEntityDead(ped, false))
        {
            _dead = true;
            return;
        }

        _restoring = true;
        API.SetEntityHealth(ped, 0);
    }

    private static int SeatOf(int ped, int vehicle)
    {
        var seats = API.GetVehicleModelNumberOfSeats(NativeFixer.GetEntityModel(vehicle));

        for (var seat = -1; seat < seats - 1; seat++)
        {
            if (API.GetPedInVehicleSeat(vehicle, seat) == ped)
            {
                return seat;
            }
        }

        return -1;
    }

    private static (float X, float Y, float Z, float H) NearestRespawnPoint(Vector3 from)
    {
        var points = ParsePoints(ClientConfig.Value(DeathSettings.RespawnPoints));

        if (points.Count == 0)
        {
            points = ParsePoints(DeathSettings.RespawnPoints.Default);
        }

        var best = points[0];
        var bestDistance = float.MaxValue;

        foreach (var point in points)
        {
            var distance = Vector3.DistanceSquared(from, new Vector3(point.X, point.Y, point.Z));

            if (distance < bestDistance)
            {
                best = point;
                bestDistance = distance;
            }
        }

        return best;
    }

    private static List<(float X, float Y, float Z, float H)> ParsePoints(string? text)
    {
        var points = new List<(float X, float Y, float Z, float H)>();

        foreach (var entry in (text ?? string.Empty).Split(';'))
        {
            var parts = entry.Split(',');

            if (parts.Length < 3)
            {
                continue;
            }

            var values = new float[4];
            var ok = true;

            for (var i = 0; i < 4; i++)
            {
                if (i >= parts.Length)
                {
                    values[i] = 0f;
                    continue;
                }

                ok &= float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]);
            }

            if (ok)
            {
                points.Add((values[0], values[1], values[2], values[3]));
            }
        }

        return points;
    }
}
