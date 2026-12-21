using System.Globalization;
using System.Numerics;

using CitizenFX.FiveM.Client;
using CitizenFX.FiveM.Shared;

using vMenu.Enhanced.Configuration;
using vMenu.Enhanced.Data.Crime;
using vMenu.Enhanced.Data.PlayerState;
using vMenu.Enhanced.Data.Ticks;
using vMenu.Enhanced.Events;
using vMenu.Enhanced.Localization;
using vMenu.Enhanced.MenuFramework;
using vMenu.Enhanced.Menus.Vehicles;
using vMenu.Enhanced.Serialization;
using vMenu.Enhanced.Storage;
using vMenu.Enhanced.Ticks;

using WantedSettings = vMenu.Enhanced.Data.Configuration.Settings.Wanted;

namespace vMenu.Enhanced.Menus.Players;

// The client half of the player driven wanted system. This machine never decides anybody's stars: it
// only reports what its own player saw, and draws what the server says. The suspect's own client
// reports nothing, so a modded client cannot hide its crimes by staying quiet.
public static class PlayerWanted
{
    private const int HudMs = 500;

    private const int SightMs = 1000;

    private const int OutfitMs = 2000;

    private const int MaskComponent = 1;

    // Masks, tops, undershirts, legs, shoes, bags, vests and decals, then hats and glasses: what a witness
    // would describe.
    private static readonly int[] OutfitComponents = [1, 3, 4, 5, 6, 8, 9, 10, 11];

    private static readonly int[] OutfitProps = [0, 1];

    private const int DispatchServices = 15;

    private const int DefaultCeiling = 5;

    private const int LosFlags = 17;

    private const int ShotsReportGapMs = 4000;

    private const int CarjackReportGapMs = 10000;

    private const int DispatchSprite = 161;

    private const int SuspectSprite = 458;

    private const int RedBlip = 1;

    private const int LastSeenAlpha = 140;

    private static readonly Dictionary<long, int> LastReported = [];

    private static readonly Dictionary<int, int> SuspectBlips = [];

    private static readonly List<int> DispatchBlips = [];

    private static bool _registered;

    private static bool _suppressing;

    private static string? _outfit;

    private static uint _reportedModel;

    private const string CallCommand = "vmenu_911_call";

    private const string IgnoreCommand = "vmenu_911_ignore";

    // Open 911 prompts, newest last, with where the assault happened.
    private static readonly List<(int Id, Vector3 At)> Reports = [];

    private static bool Enabled => ClientConfig.Value(WantedSettings.Enabled);

    private static bool LocalIsPolice => StateBags.Get<bool>(StateBags.LocalPlayerBag, PlayerStateKeys.LeoOnDuty);

    public static void Initialize()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;

        var hud = TickRegistry.Register("Wanted.Hud", Hud, TickRate.Every(HudMs), () => Enabled, onStopped: StopSuppressing);
        var witness = TickRegistry.Register("Wanted.Witness", Witness, TickRate.PerFrame, () => Enabled);
        var sight = TickRegistry.Register("Wanted.Sight", Sight, TickRate.Every(SightMs), () => Enabled, onStopped: ClearSuspects);
        var outfit = TickRegistry.Register("Wanted.Outfit", Outfit, TickRate.Every(OutfitMs), () => Enabled, onStopped: () => _outfit = null);

        ClientConfig.AddEventListenerFor([WantedSettings.Enabled], () =>
        {
            hud.Reevaluate();
            witness.Reevaluate();
            sight.Reevaluate();
            outfit.Reevaluate();
        });

        API.OnNetEvent(WantedEvents.Dispatch, new Action<int, string, int, float, float, float, int>(OnDispatch), false);
        API.OnNetEvent(WantedEvents.Suspects, new Action<string[]>(OnSuspects), false);
        API.OnNetEvent(WantedEvents.Charged, new Action<int, int>(OnCharged), false);
        API.OnNetEvent(WantedEvents.Returned, new Action<int, string, int, float, float, float>(OnReturned), false);
        API.OnNetEvent(WantedEvents.ReportPrompt, new Action<int, bool, int, float, float, float>(OnReportPrompt), false);
        API.OnNetEvent(WantedEvents.ReportClose, new Action<int>(CloseReport), false);

        SharedAPI.Commands.RegisterCommand(CallCommand, false, new Action<string>(_ => CallNewestReport()));
        SharedAPI.Commands.RegisterCommand(IgnoreCommand, false, new Action<string>(_ => IgnoreNewestReport()));
        Native.RegisterKeyMapping(CallCommand, "vMenu: Call 911 about an assault you saw", "keyboard", "Y");
        Native.RegisterKeyMapping(IgnoreCommand, "vMenu: Ignore the 911 prompt", "keyboard", "BACK");
    }

    // NPC police stay switched off for as long as the system is on, while the fake stars show the server's count.
    private static void Hud()
    {
        var player = Native.PlayerId();

        _suppressing = true;

        Native.SetMaxWantedLevel(0);

        for (var service = 1; service <= DispatchServices; service++)
        {
            Native.EnableDispatchService(service, false);
        }

        if (Native.GetPlayerWantedLevel(player) > 0)
        {
            Native.ClearPlayerWantedLevel(player);
        }

        var stars = Math.Clamp(StateBags.Get<int>(StateBags.LocalPlayerBag, PlayerStateKeys.Wanted), 0, 5);

        Native.SetFakeWantedLevel(stars);

        ReportVehicle(stars);
    }

    // While wanted, tell the server what we are driving, so the police and the department panel can name it.
    // The server checks the model against the vehicle it can see us in.
    private static void ReportVehicle(int stars)
    {
        var vehicle = stars > 0 ? Native.GetVehiclePedIsIn(Native.PlayerPedId(), false) : 0;

        if (vehicle == 0)
        {
            _reportedModel = 0;
            return;
        }

        var model = Native.GetEntityModel(vehicle);

        if (model == _reportedModel)
        {
            return;
        }

        _reportedModel = model;

        API.EmitServer(
            WantedEvents.ReportVehicle,
            unchecked((int)model),
            VehicleModelNames.Resolve(model),
            VehicleSpawning.DisplayName(model));
    }

    private static void StopSuppressing()
    {
        if (!_suppressing)
        {
            return;
        }

        _suppressing = false;

        Native.SetFakeWantedLevel(0);

        for (var service = 1; service <= DispatchServices; service++)
        {
            Native.EnableDispatchService(service, true);
        }

        // Never Wanted in player options keeps its own hold on the ceiling.
        if (!UserDefaults.PlayerNeverWanted.Value)
        {
            Native.SetMaxWantedLevel(DefaultCeiling);
        }
    }

    // Every frame, because a shot is only visible for a frame or two. Only players already near enough are looked at.
    private static void Witness()
    {
        var me = Native.PlayerPedId();

        if (me == 0 || Native.IsEntityDead(me, false))
        {
            return;
        }

        PlayerRoster.Refresh();

        var myServerId = Native.GetPlayerServerId(Native.PlayerId());
        var myCoords = Native.GetEntityCoords(me, true);
        var range = ClientConfig.Value(WantedSettings.WitnessRange);

        // Being dragged out of your own car needs no line of sight.
        if (Native.IsPedBeingJacked(me))
        {
            var jacker = Native.GetPedsJacker(me);

            foreach (var player in PlayerRoster.All)
            {
                if (player.Ped == jacker && player.ServerId != myServerId)
                {
                    Report(player.ServerId, WantedCrime.Carjack, CarjackReportGapMs, IsMasked(jacker));
                }
            }
        }

        foreach (var player in PlayerRoster.All)
        {
            if (player.ServerId == myServerId || Vector3.DistanceSquared(player.Position, myCoords) > range * range)
            {
                continue;
            }

            var ped = player.Ped;
            var shooting = Native.IsPedShooting(ped);
            var jacking = !shooting && Native.IsPedJacking(ped);

            if (!shooting && !jacking)
            {
                continue;
            }

            var crime = shooting ? WantedCrime.Shots : WantedCrime.Carjack;
            var gap = shooting ? ShotsReportGapMs : CarjackReportGapMs;

            if (OnCooldown(player.ServerId, crime, gap)
                || StateBags.GetPlayer<bool>(player.ServerId, PlayerStateKeys.LeoOnDuty)
                || !Native.HasEntityClearLosToEntity(me, ped, LosFlags))
            {
                continue;
            }

            Report(player.ServerId, crime, gap, IsMasked(ped));
        }
    }

    private static bool IsMasked(int ped) => Native.GetPedDrawableVariation(ped, MaskComponent) > 0;

    // Changing clothes while wanted is reported, and the server decides whether anybody could have seen it.
    private static void Outfit()
    {
        var ped = Native.PlayerPedId();

        if (ped == 0)
        {
            return;
        }

        var parts = new List<int>(32) { (int)Native.GetEntityModel(ped) };

        foreach (var component in OutfitComponents)
        {
            parts.Add(Native.GetPedDrawableVariation(ped, component));
            parts.Add(Native.GetPedTextureVariation(ped, component));
        }

        foreach (var prop in OutfitProps)
        {
            parts.Add(Native.GetPedPropIndex(ped, prop, false));
            parts.Add(Native.GetPedPropTextureIndex(ped, prop));
        }

        var signature = string.Join(",", parts);
        var previous = _outfit;

        _outfit = signature;

        if (previous is null || previous == signature)
        {
            return;
        }

        if (StateBags.Get<int>(StateBags.LocalPlayerBag, PlayerStateKeys.Wanted) > 0)
        {
            API.EmitServer(WantedEvents.ReportOutfit);
        }
    }

    // On-duty police tell the server which wanted players they can see, which keeps those suspects locked.
    private static void Sight()
    {
        if (!LocalIsPolice)
        {
            if (SuspectBlips.Count > 0)
            {
                ClearSuspects();
            }

            return;
        }

        var me = Native.PlayerPedId();

        if (me == 0 || Native.IsEntityDead(me, false))
        {
            return;
        }

        PlayerRoster.Refresh();

        var myServerId = Native.GetPlayerServerId(Native.PlayerId());
        var myCoords = Native.GetEntityCoords(me, true);
        var range = ClientConfig.Value(WantedSettings.SightRange);
        var maskedRange = range * Math.Clamp(ClientConfig.Value(WantedSettings.MaskSightMultiplier), 0f, 1f);
        List<string>? seen = null;

        foreach (var player in PlayerRoster.All)
        {
            if (player.ServerId == myServerId
                || Vector3.DistanceSquared(player.Position, myCoords) > range * range
                || StateBags.GetPlayer<int>(player.ServerId, PlayerStateKeys.Wanted) <= 0)
            {
                continue;
            }

            // A mask means getting closer before you can tell it is them.
            var limit = IsMasked(player.Ped) ? maskedRange : range;

            if (Vector3.DistanceSquared(player.Position, myCoords) > limit * limit
                || !Native.HasEntityClearLosToEntity(me, player.Ped, LosFlags))
            {
                continue;
            }

            (seen ??= []).Add(player.ServerId.ToString(CultureInfo.InvariantCulture));

            // Pursuit lock: the blip follows the suspect live while they are in sight.
            if (SuspectBlips.TryGetValue(player.ServerId, out var blip) && Native.DoesBlipExist(blip))
            {
                Native.SetBlipCoords(blip, player.Position.X, player.Position.Y, player.Position.Z);
            }
        }

        if (seen is not null)
        {
            API.EmitServer(WantedEvents.ReportSighting, string.Join(",", seen));
        }
    }

    private static bool OnCooldown(int suspect, WantedCrime crime, int gapMs) =>
        LastReported.TryGetValue(Key(suspect, crime), out var at) && Native.GetGameTimer() - at < gapMs;

    private static void Report(int suspect, WantedCrime crime, int gapMs, bool masked)
    {
        if (OnCooldown(suspect, crime, gapMs))
        {
            return;
        }

        LastReported[Key(suspect, crime)] = Native.GetGameTimer();

        API.EmitServer(WantedEvents.ReportWitness, suspect, (int)crime, masked);
    }

    private static long Key(int suspect, WantedCrime crime) => ((long)suspect * 8) + (int)crime;

    // Our own stars went up: say why, so a player knows what they did.
    private static void OnCharged(int crime, int stars)
    {
        if (!Enabled)
        {
            return;
        }

        var starText = MenuText.Literal(Math.Clamp(stars, 0, 5).ToString(CultureInfo.InvariantCulture));

        Notifications.Warning(crime == 0
            ? MenuText.Key(Loc.Wanted.ChargedByStaff, ("stars", starText))
            : MenuText.Key(Loc.Wanted.Charged, ("stars", starText), ("crime", MenuText.Key(CrimeKey((WantedCrime)crime)))));
    }

    // A character who logged off wanted has loaded back in: alert, with a dispatch blip where they were last seen.
    private static void OnReturned(int suspect, string name, int stars, float x, float y, float z)
    {
        if (!Enabled)
        {
            return;
        }

        var player = MenuText.Literal(name);

        Notifications.Warning(MenuText.Key(
            Loc.Wanted.Returned,
            ("player", player),
            ("stars", MenuText.Literal(stars.ToString(CultureInfo.InvariantCulture)))));

        if (x == 0f && y == 0f)
        {
            return;
        }

        var blip = Native.AddBlipForCoord(x, y, z);

        Native.SetBlipSprite(blip, DispatchSprite);
        Native.SetBlipColour(blip, RedBlip);
        Native.SetBlipScale(blip, 1.1f);
        Name(blip, MenuText.Key(Loc.Wanted.DispatchBlip, ("player", player)));

        DispatchBlips.Add(blip);

        _ = RemoveLaterAsync(blip, Math.Max(1, ClientConfig.Value(WantedSettings.DispatchBlipSeconds)) * 1000);
    }

    private static void OnDispatch(int suspect, string name, int crime, float x, float y, float z, int stars)
    {
        if (!Enabled)
        {
            return;
        }

        var player = MenuText.Literal(name);
        var starText = MenuText.Literal(stars.ToString(CultureInfo.InvariantCulture));

        Notifications.Warning(MenuText.Key(
            Loc.Wanted.Dispatch,
            ("player", player),
            ("stars", starText),
            ("crime", MenuText.Key(CrimeKey((WantedCrime)crime)))));

        var blip = Native.AddBlipForCoord(x, y, z);

        Native.SetBlipSprite(blip, DispatchSprite);
        Native.SetBlipColour(blip, RedBlip);
        Native.SetBlipScale(blip, 1.1f);
        Name(blip, MenuText.Key(Loc.Wanted.DispatchBlip, ("player", player)));

        DispatchBlips.Add(blip);

        _ = RemoveLaterAsync(blip, Math.Max(1, ClientConfig.Value(WantedSettings.DispatchBlipSeconds)) * 1000);
    }

    private static async Task RemoveLaterAsync(int blip, int delayMs)
    {
        await API.Delay(delayMs);

        DispatchBlips.Remove(blip);
        Destroy(blip);
    }

    private static void OnSuspects(string[] rows)
    {
        var present = new HashSet<int>();

        foreach (var row in rows ?? [])
        {
            if (!WantedSuspect.TryParse(row, out var serverId, out var stars, out var x, out var y, out var z, out var locked, out var name))
            {
                continue;
            }

            present.Add(serverId);

            if (!SuspectBlips.TryGetValue(serverId, out var blip) || !Native.DoesBlipExist(blip))
            {
                blip = Native.AddBlipForCoord(x, y, z);
                Native.SetBlipSprite(blip, SuspectSprite);
                Native.SetBlipColour(blip, RedBlip);
                Native.SetBlipCategory(blip, 7);
                SuspectBlips[serverId] = blip;
            }
            else if (!locked || !PlayerRoster.IsStreamed(serverId))
            {
                Native.SetBlipCoords(blip, x, y, z);
            }

            Native.SetBlipAlpha(blip, locked ? 255 : LastSeenAlpha);
            Native.SetBlipFlashes(blip, locked);

            var args = new[]
            {
                ("player", MenuText.Literal(name)),
                ("stars", MenuText.Literal(stars.ToString(CultureInfo.InvariantCulture))),
            };

            Name(blip, MenuText.Key(locked ? Loc.Wanted.SuspectBlip : Loc.Wanted.LastSeenBlip, args));
        }

        foreach (var serverId in SuspectBlips.Keys.Where(id => !present.Contains(id)).ToArray())
        {
            Destroy(SuspectBlips[serverId]);
            SuspectBlips.Remove(serverId);
        }
    }

    private static void ClearSuspects()
    {
        foreach (var blip in SuspectBlips.Values)
        {
            Destroy(blip);
        }

        SuspectBlips.Clear();
    }

    private static string CrimeKey(WantedCrime crime) => crime switch
    {
        WantedCrime.Shots => Loc.Wanted.CrimeShots,
        WantedCrime.Carjack => Loc.Wanted.CrimeCarjack,
        WantedCrime.AssaultPolice => Loc.Wanted.CrimeAssaultPolice,
        _ => Loc.Wanted.CrimeAssault,
    };

    private static void Name(int blip, MenuText text)
    {
        Native.BeginTextCommandSetBlipName("STRING");
        Native.AddTextComponentSubstringPlayerName(text.Resolve(Localizer.Current));
        Native.EndTextCommandSetBlipName(blip);
    }

    private static void Destroy(int handle)
    {
        if (!Native.DoesBlipExist(handle))
        {
            return;
        }

        var doomed = handle;

        Native.RemoveBlip(ref doomed);
    }

    // An assault happened to us or near us. Nothing is locked: the prompt is a small card with a key to call and a
    // key to ignore, so a fight in progress carries on.
    private static void OnReportPrompt(int id, bool victim, int seconds, float x, float y, float z)
    {
        if (!Enabled)
        {
            return;
        }

        Reports.RemoveAll(r => r.Id == id);
        Reports.Add((id, new Vector3(x, y, z)));

        Native.SendNuiMessage(ClientJson.Serialize(new ReportPromptMessage
        {
            Id = id,
            Title = Text(victim ? Loc.Wanted.ReportVictimTitle : Loc.Wanted.ReportWitnessTitle),
            Text = Text(Loc.Wanted.ReportText),
            CallLabel = Text(Loc.Wanted.ReportCallButton),
            IgnoreLabel = Text(Loc.Wanted.ReportIgnoreButton),
            CallKey = KeyName(CallCommand, "Y"),
            IgnoreKey = KeyName(IgnoreCommand, "BACKSPACE"),
            Seconds = Math.Max(1, seconds),
        }));
    }

    private static void CloseReport(int id)
    {
        Reports.RemoveAll(r => r.Id == id);
        Native.SendNuiMessage(ClientJson.Serialize(new ReportCloseMessage { Id = id }));
    }

    private static void CallNewestReport()
    {
        if (Reports.Count == 0)
        {
            return;
        }

        var (id, at) = Reports[Reports.Count - 1];

        CloseReport(id);

        Native.GetStreetNameAtCoord(at.X, at.Y, at.Z, out var street, out var crossing);

        var place = Native.GetStreetNameFromHashKey((uint)street);

        if (crossing != 0)
        {
            place += " / " + Native.GetStreetNameFromHashKey((uint)crossing);
        }

        API.EmitServer(WantedEvents.ReportCall, id, place);

        Notifications.Info(MenuText.Key(Loc.Wanted.ReportPlaced));
    }

    private static void IgnoreNewestReport()
    {
        if (Reports.Count > 0)
        {
            CloseReport(Reports[Reports.Count - 1].Id);
        }
    }

    private static string Text(string key) => MenuText.Key(key).Resolve(Localizer.Current);

    // The key the player actually bound, as the game prints it, so a rebind shows the right letter.
    private static string KeyName(string command, string fallback)
    {
        var button = Native.GetControlInstructionalButton(0, API.HashSigned(command) | int.MinValue, true) ?? string.Empty;

        return button.StartsWith("t_", StringComparison.Ordinal) && button.Length > 2 ? button.Substring(2) : fallback;
    }

    private sealed class ReportPromptMessage
    {
        public string Type { get; } = "report_prompt";

        public required int Id { get; init; }

        public required string Title { get; init; }

        public required string Text { get; init; }

        public required string CallLabel { get; init; }

        public required string IgnoreLabel { get; init; }

        public required string CallKey { get; init; }

        public required string IgnoreKey { get; init; }

        public required int Seconds { get; init; }
    }

    private sealed class ReportCloseMessage
    {
        public string Type { get; } = "report_prompt_close";

        public required int Id { get; init; }
    }
}
