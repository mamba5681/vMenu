using System.Globalization;
using System.Numerics;

using CitizenFX.FiveM.Server;
using CitizenFX.FiveM.Server.Entities;
using CitizenFX.FiveM.Shared;
using CitizenFX.FiveM.Shared.Serialization;

using vMenu.Enhanced.BrokenNatives.Server;
using vMenu.Enhanced.Configuration.Server;
using vMenu.Enhanced.Data.Crime;
using vMenu.Enhanced.Data.Permissions;
using vMenu.Enhanced.Data.PlayerState;
using vMenu.Enhanced.Data.Ticks;
using vMenu.Enhanced.Logging;
using vMenu.Enhanced.Permissions.Server;
using vMenu.Enhanced.Players.Server;
using vMenu.Enhanced.Serialization.Server;
using vMenu.Enhanced.Ticks.Server;
using vMenu.Enhanced.Webhooks.Server;

using WantedSettings = vMenu.Enhanced.Data.Configuration.Settings.Wanted;

namespace vMenu.Enhanced.Actions.Server.Handlers;

// The player driven wanted level. Everything that changes a player's heat happens here, on the server:
// clients only ever say what they saw, and every claim is checked against where the two players really
// are. Assault is read from the game's own weaponDamageEvent, which the attacker's machine raises, so the
// one who could lie about it is the one it would hurt.
//
// Heat belongs to a character, not a connection. With ND_Core running, wanted_bridge.lua tells this class
// which charid each player is playing, loads the character's saved heat from MariaDB through oxmysql, and
// saves it back when asked. Logging out or crashing mid chase keeps the stars. Without ND_Core, heat is
// kept per connection and lost on disconnect.
public static class WantedSystem
{
    private const string DamageEvent = "weaponDamageEvent";

    private const string DroppedEvent = "playerDropped";

    private const string ClearCommand = "clearwanted";

    private const string SetCommand = "setwanted";

    private const string CheckCommand = "checkwanted";

    private const string ListCommand = "wantedlist";

    private const float MaxHeat = 150f;

    // Stars from heat. Index is the star count, value the heat it starts at.
    private static readonly float[] StarThresholds = [0f, 8f, 20f, 45f, 70f, 100f];

    // Positions move between a client seeing something and the server hearing about it, so ranges get
    // this much slack on top of the configured value.
    private const float RangeSlack = 20f;

    // Damage is checked over a long range because of rifles, but not the whole map.
    private const float MaxAssaultRange = 600f;

    private const int ShotsCooldownMs = 5000;

    private const int CarjackCooldownMs = 15000;

    private const int AssaultCooldownMs = 3000;

    // How long the victim and bystanders have to call an assault in.
    private const int ReportWindowMs = 25000;

    // A sighting this recent keeps the suspect locked: officers see them live, and their stars hold.
    private const int LockMs = 5000;

    // An outfit change only counts as ditching clothes once nobody has seen the suspect for this long.
    private const int OutfitUnseenMs = 10000;

    private const int WitnessBurstAllowance = 12;

    private const int WitnessBurstWindowMs = 5000;

    private const int SightingMinimumGapMs = 750;

    private const long TickMs = 1000;

    private const int BroadcastEveryTicks = 2;

    private const int SaveEveryTicks = 60;

    // Online wanted characters are written this often so the department panel's map can follow them.
    private const int LiveSaveEveryTicks = 5;

    // Heat records: keyed by charid when the player has an ND_Core character, otherwise by minus the server id.
    private static readonly Dictionary<long, Heat> Heats = [];

    // Which record each connected player is using right now.
    private static readonly Dictionary<int, long> KeyOf = [];

    // Keyed by record * 8 + crime, or record * 1_000_000 + victim for assault.
    private static readonly Dictionary<long, int> Cooldowns = [];

    private static readonly PlayerWindows WitnessBursts = new();

    private static readonly Dictionary<int, int> LastSighting = [];

    // Assaults nobody has called in yet, by incident id.
    private static readonly Dictionary<int, Incident> Incidents = [];

    private static int _nextIncident;

    // The model each wanted player's client says it is driving, as (model hash, spawn name, label).
    private static readonly Dictionary<int, (int Model, string Name, string Label)> VehicleLabels = [];

    private static readonly HashSet<int> PoliceShown = [];

    private static bool _registered;

    private static int _ticks;

    private static bool _wasEnabled;

    private static bool Enabled => ServerConfig.Value(WantedSettings.Enabled);

    private static string PoliceRole => ServerConfig.Value(WantedSettings.PoliceRole);

    // Stars are only given inside the current AOP (plus a margin). Set by wanted_aop.lua; statewide until it speaks.
    private static WantedAop _aop = WantedAop.Anywhere;

    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;

        API.OnNetEvent(WantedEvents.ReportWitness, new Action<Player, int, int, bool>(OnWitness), false);
        API.OnNetEvent(WantedEvents.ReportSighting, new Action<Player, string>(OnSighting), false);
        API.OnNetEvent(WantedEvents.ReportOutfit, new Action<Player>(OnOutfitChanged), false);
        API.OnNetEvent(WantedEvents.ReportCall, new Action<Player, int, string>(OnReportCall), false);
        API.OnNetEvent(WantedEvents.ReportVehicle, new Action<Player, int, string, string>(OnVehicleReport), false);
        API.OnEvent(DamageEvent, new Action<MessagePackBuffer?, MessagePackBuffer?>(OnDamage), false);
        API.OnEvent(DroppedEvent, new Action<int, string?>(OnPlayerDropped), false);

        // Local events, so only a server resource (wanted_bridge.lua) can raise them.
        API.OnEvent(WantedEvents.CharacterLoaded, new Action<int, int, bool, float, float, float, float, string?>(OnCharacterLoaded), false);
        API.OnEvent(WantedEvents.Aop, new Action<string?, string?, float>(OnAop), false);
        API.OnEvent(WantedEvents.CharacterUnloaded, new Action<int, int>(OnCharacterUnloaded), false);

        SharedAPI.Commands.RegisterCommand(ClearCommand, false, new Action<int, string>(OnClearCommand));
        SharedAPI.Commands.RegisterCommand(SetCommand, false, new Action<int, string>(OnSetCommand));
        SharedAPI.Commands.RegisterCommand(CheckCommand, false, new Action<int, string>(OnCheckCommand));
        SharedAPI.Commands.RegisterCommand(ListCommand, false, new Action<int, string>(OnListCommand));

        // For other resources: exports.vMenu:getWantedStars(serverId) is the authoritative star count. ND_Characters
        // uses it to refuse a character switch while the current character is wanted. Runs inside the caller's
        // invoke, so it only reads the records (no natives).
        API.Exports.Local.Set("getWantedStars", new Func<object?, int>(ExportStars));

        DutyGate.Changed += OnDutyChanged;

        ServerConfig.AddEventListenerFor([WantedSettings.Enabled, WantedSettings.PoliceRole], OnSettingsChanged);

        ServerTickRegistry.Register("Wanted.Tick", Tick, TickRate.Every(TickMs));

        _wasEnabled = Enabled;

        ShareEnabled(_wasEnabled);
    }

    // Clients only switch off NPC police and GTA's own stars when they see the system on. A server.cfg that uses
    // `set` instead of `setr` for vMenu.Enhanced.Wanted.Enabled would hide it from them, so publish it ourselves.
    private static void ShareEnabled(bool enabled)
    {
        Native.SetConvarReplicated(WantedSettings.Enabled.Name, enabled ? "true" : "false");

        Log.Info(enabled
            ? "[Wanted] The player driven wanted system is on: NPC police are off and heat is saved to character_heat."
            : "[Wanted] The player driven wanted system is off (vMenu.Enhanced.Wanted.Enabled). GTA's own NPC police and stars apply.");
    }

    public static bool IsPolice(int serverId) => DutyGate.IsOnDutyAs(serverId, PoliceRole);

    public static int StarsOf(int serverId) => Active(serverId)?.Stars ?? 0;

    // Export: stars of a player (0 when the system is off or the id is not a number).
    private static int ExportStars(object? serverId)
    {
        try
        {
            return Enabled && serverId is not null ? StarsOf(Convert.ToInt32(serverId, CultureInfo.InvariantCulture)) : 0;
        }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException)
        {
            return 0;
        }
    }

    // Witness reports. The witness says who did what. The server checks the witness and the suspect are both
    // real, in the same routing bucket, and close enough for the witness to have seen it.
    private static void OnWitness([FromSource] Player source, int suspect, int crime, bool masked)
    {
        if (!Enabled
            || suspect == source.Handle
            || crime is not ((int)WantedCrime.Shots or (int)WantedCrime.Carjack)
            || !TakeWitnessAllowance(source.Handle))
        {
            return;
        }

        if (IsPolice(suspect))
        {
            return;
        }

        var range = ServerConfig.Value(WantedSettings.WitnessRange) + RangeSlack;

        if (!Near(source.Handle, suspect, range, out var suspectCoords))
        {
            Log.Debug($"[Wanted] Ignored a report from {source.Name} ({source.Handle}) about {suspect}: not within {range:0}m of them.");

            return;
        }

        var kind = (WantedCrime)crime;
        var cooldown = kind == WantedCrime.Shots ? ShotsCooldownMs : CarjackCooldownMs;
        var record = Get(suspect);
        var byPolice = IsPolice(source.Handle);

        if (!TakeCooldown((record.Key * 8) + crime, cooldown))
        {
            // Already counted, but a cop seeing it still locks the suspect.
            if (byPolice)
            {
                Seen(record, suspectCoords);
            }

            return;
        }

        float heat = kind == WantedCrime.Shots
            ? ServerConfig.Value(WantedSettings.ShotsHeat)
            : ServerConfig.Value(WantedSettings.CarjackHeat);

        if (byPolice)
        {
            heat *= Math.Max(1f, ServerConfig.Value(WantedSettings.PoliceWitnessMultiplier));
        }

        // A mask makes the witness less sure who it was.
        if (masked)
        {
            heat *= Math.Clamp(ServerConfig.Value(WantedSettings.MaskHeatMultiplier), 0f, 1f);
        }

        Log.Info(
            $"[Wanted] {Name(suspect)} ({suspect}{CharText(record)}): {Describe(kind)}{(masked ? " (masked)" : string.Empty)}, "
            + $"seen by {source.Name} ({source.Handle}){(byPolice ? ", on-duty police" : string.Empty)}.");

        AddHeat(record, heat, kind, suspectCoords, byPolice);
    }

    private static void OnSighting([FromSource] Player source, string suspects)
    {
        if (!Enabled || string.IsNullOrEmpty(suspects) || suspects.Length > 2048 || !IsPolice(source.Handle))
        {
            return;
        }

        var now = Now();

        if (LastSighting.TryGetValue(source.Handle, out var at) && now - at < SightingMinimumGapMs)
        {
            return;
        }

        LastSighting[source.Handle] = now;

        var range = ServerConfig.Value(WantedSettings.SightRange) + RangeSlack;

        foreach (var part in suspects.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var suspect)
                || suspect == source.Handle
                || Active(suspect) is not { Stars: > 0 } record
                || !Near(source.Handle, suspect, range, out var coords))
            {
                continue;
            }

            Seen(record, coords);
        }
    }

    // The suspect's own client says it changed clothes. It can only ever lower its own stars, once per
    // crime spree, so the server checks nobody could have seen the change rather than trusting the claim.
    private static void OnOutfitChanged([FromSource] Player source)
    {
        if (!Enabled || Active(source.Handle) is not { Stars: > 0 } record || record.OutfitBoostUsed)
        {
            return;
        }

        var now = Now();

        if (now - record.LastSeenAt < OutfitUnseenMs || now - record.LastCrimeAt < OutfitUnseenMs)
        {
            return;
        }

        var clearance = Math.Max(0f, ServerConfig.Value(WantedSettings.OutfitClearance));
        var sight = ServerConfig.Value(WantedSettings.SightRange);

        foreach (var player in ConnectedPlayers.All())
        {
            if (player.ServerId == source.Handle)
            {
                continue;
            }

            if (Near(player.ServerId, source.Handle, IsPolice(player.ServerId) ? sight : clearance, out _))
            {
                return;
            }
        }

        record.OutfitBoostUsed = true;

        // One star off, never the whole warrant.
        record.Score = StarThresholds[record.Stars - 1];
        record.NextDecayAt = now + (Math.Max(1, ServerConfig.Value(WantedSettings.DecaySeconds)) * 1000);
        record.Dirty = true;

        Log.Info($"[Wanted] {source.Name} ({source.Handle}{CharText(record)}) changed clothes out of sight and dropped a star.");

        Publish(record);
    }

    // Assault, straight from the game. The sender is the attacker; the hit entity is resolved to a player.
    private static void OnDamage(MessagePackBuffer? sender, MessagePackBuffer? data)
    {
        if (!Enabled || data is null || Sender(sender) is not int attacker || IsPolice(attacker))
        {
            return;
        }

        var fields = Read<Dictionary<string, MessagePackBuffer>>(data);

        if (fields is null || !TryNumber(fields, "hitGlobalId", out var networkId) || networkId <= 0)
        {
            return;
        }

        var entity = Native.NetworkGetEntityFromNetworkId((int)networkId);

        if (entity == 0 || !Native.DoesEntityExist(entity))
        {
            return;
        }

        var victim = ConnectedPlayers.Owning(ConnectedPlayers.All(), entity);

        if (victim is null || victim.ServerId == attacker)
        {
            return;
        }

        if (!Near(victim.ServerId, attacker, MaxAssaultRange, out var attackerCoords))
        {
            return;
        }

        var record = Get(attacker);

        if (!TakeCooldown((record.Key * 1_000_000) + victim.ServerId, AssaultCooldownMs))
        {
            return;
        }

        var onPolice = IsPolice(victim.ServerId);
        var kind = onPolice ? WantedCrime.AssaultPolice : WantedCrime.Assault;
        float heat = onPolice
            ? ServerConfig.Value(WantedSettings.AssaultPoliceHeat)
            : ServerConfig.Value(WantedSettings.AssaultHeat);

        Log.Info($"[Wanted] {Name(attacker)} ({attacker}{CharText(record)}): {Describe(kind)}, hurt {victim.Name} ({victim.ServerId}).");

        // Hurting an officer, or doing it where an on-duty officer is close enough to see, is automatic. Anything
        // else only counts once the victim or a bystander calls it in.
        var policeNearby = onPolice || PoliceWithin(attacker, ServerConfig.Value(WantedSettings.WitnessRange));

        if (policeNearby)
        {
            AddHeat(record, heat, kind, attackerCoords, true);
            return;
        }

        OpenIncident(record, attacker, victim.ServerId, attackerCoords);
    }

    private static bool PoliceWithin(int suspect, float range)
    {
        foreach (var player in ConnectedPlayers.All())
        {
            if (player.ServerId != suspect && IsPolice(player.ServerId) && Near(player.ServerId, suspect, range, out _))
            {
                return true;
            }
        }

        return false;
    }

    // Asks the victim and every other player within witness range whether to call 911. Nothing happens to the
    // suspect unless one of them does.
    private static void OpenIncident(Heat record, int suspect, int victim, Vector3 coords)
    {
        if (!AnyPoliceOnDuty(suspect) || !InAop(coords))
        {
            return;
        }

        var now = Now();

        foreach (var open in Incidents.Values)
        {
            if (open.RecordKey == record.Key && open.Victim == victim && now < open.ExpiresAt)
            {
                return;
            }
        }

        var incident = new Incident
        {
            Id = ++_nextIncident,
            RecordKey = record.Key,
            Suspect = suspect,
            Victim = victim,
            Coords = coords,
            ExpiresAt = now + ReportWindowMs,
        };

        incident.Callers.Add(victim);

        var range = ServerConfig.Value(WantedSettings.WitnessRange);

        foreach (var player in ConnectedPlayers.All())
        {
            if (player.ServerId != suspect && player.ServerId != victim && Near(player.ServerId, suspect, range, out _))
            {
                incident.Callers.Add(player.ServerId);
            }
        }

        Incidents[incident.Id] = incident;

        foreach (var caller in incident.Callers)
        {
            API.EmitClient(caller, WantedEvents.ReportPrompt, incident.Id, caller == victim, ReportWindowMs / 1000, coords.X, coords.Y, coords.Z);
        }
    }

    private static void OnReportCall([FromSource] Player source, int incidentId, string street)
    {
        var caller = source.Handle;

        if (!Incidents.TryGetValue(incidentId, out var incident) || !incident.Callers.Contains(caller))
        {
            return;
        }

        Incidents.Remove(incidentId);
        CloseIncident(incident, except: caller);

        if (Now() >= incident.ExpiresAt || !Heats.TryGetValue(incident.RecordKey, out var record))
        {
            return;
        }

        AddHeat(record, ServerConfig.Value(WantedSettings.AssaultHeat), WantedCrime.Assault, incident.Coords, false);

        var callerRecord = Active(caller);
        var place = (street ?? string.Empty).Trim();

        NativeFixer.EmitLocal(
            WantedEvents.CadCall,
            record.CharId,
            record.ServerId > 0 ? Name(record.ServerId) : string.Empty,
            Describe(WantedCrime.Assault),
            incident.Coords.X,
            incident.Coords.Y,
            incident.Coords.Z,
            callerRecord?.CharId ?? 0,
            Name(caller),
            caller == incident.Victim,
            place.Length > 100 ? place.Substring(0, 100) : place,
            record.Stars);

        Log.Info($"[Wanted] {Name(caller)} ({caller}) called 911 about {Name(incident.Suspect)} ({incident.Suspect}{CharText(record)}).");
    }

    private static void CloseIncident(Incident incident, int except)
    {
        foreach (var caller in incident.Callers)
        {
            if (caller != except && Native.DoesPlayerExist(Targets.Id(caller)))
            {
                API.EmitClient(caller, WantedEvents.ReportClose, incident.Id);
            }
        }
    }

    private static void ExpireIncidents(int now)
    {
        List<int>? done = null;

        foreach (var incident in Incidents.Values)
        {
            if (now >= incident.ExpiresAt)
            {
                (done ??= []).Add(incident.Id);
            }
        }

        if (done is null)
        {
            return;
        }

        foreach (var id in done)
        {
            CloseIncident(Incidents[id], except: 0);
            Incidents.Remove(id);
        }
    }

    private static void AddHeat(Heat record, float amount, WantedCrime kind, Vector3 coords, bool seenByPolice)
    {
        // No wanted levels while nobody is on duty as police (there is nobody to chase them), or for crimes well outside
        // the AOP (players who are not part of the roleplay). Staff /setwanted still works.
        if (amount <= 0f || !AnyPoliceOnDuty(record.ServerId) || !InAop(coords))
        {
            return;
        }

        var now = Now();
        var before = record.Stars;

        record.Score = Math.Min(MaxHeat, record.Score + amount);
        Spot(record, coords);
        record.LastCrimeAt = now;
        record.Reason = Describe(kind);
        record.OutfitBoostUsed = false;
        record.Dirty = true;

        if (seenByPolice)
        {
            record.LastSeenAt = now;
        }

        Publish(record);

        Charged(record, before, (int)kind);

        Dispatch(record, kind, coords);
    }

    private static bool InAop(Vector3 coords) => _aop.Allows(coords.X, coords.Y);

    private static void OnAop(string? name, string? areas, float margin)
    {
        var next = WantedAop.Parse(name, areas, margin);

        if (next.Name != _aop.Name || next.Restricted != _aop.Restricted || Math.Abs(next.Margin - _aop.Margin) > 0.5f)
        {
            Log.Info(next.Restricted
                ? $"[Wanted] AOP is {next.Name}: stars only count within {next.Margin:0} m of it."
                : $"[Wanted] AOP is {(next.Name.Length > 0 ? next.Name : "not set")}: stars count everywhere.");
        }

        _aop = next;
    }

    private static bool AnyPoliceOnDuty(int except)
    {
        foreach (var player in ConnectedPlayers.All())
        {
            if (player.ServerId != except && IsPolice(player.ServerId))
            {
                return true;
            }
        }

        return false;
    }

    // Tells the suspect why their stars just went up. Nothing when the stars stayed the same.
    private static void Charged(Heat record, int before, int crime)
    {
        if (record.ServerId > 0 && record.Stars > before)
        {
            API.EmitClient(record.ServerId, WantedEvents.Charged, crime, record.Stars);
        }
    }

    private static void Seen(Heat record, Vector3 coords)
    {
        record.LastSeenAt = Now();
        Spot(record, coords);
    }

    // A real player saw where the suspect is (an officer, a witness, or just someone close by). This is the only way
    // the last-known position, and the vehicle they were in, ever move.
    private static void Spot(Heat record, Vector3 coords)
    {
        record.LastKnown = coords;
        record.Spotted = true;

        if (record.ServerId <= 0 || Targets.PedOf(record.ServerId) is not { } ped)
        {
            return;
        }

        var vehicle = Native.GetVehiclePedIsIn(ped, false);

        if (vehicle == 0)
        {
            record.VehicleModel = string.Empty;
            record.VehicleLabel = string.Empty;
            record.VehiclePlate = string.Empty;
            return;
        }

        var model = unchecked((int)(uint)Native.GetEntityModel(vehicle));
        int primary = -1, secondary = -1;
        Native.GetVehicleColours(vehicle, out primary, out secondary);

        record.VehiclePlate = (Native.GetVehicleNumberPlateText(vehicle) ?? string.Empty).Trim();
        record.VehiclePrimary = primary;
        record.VehicleSecondary = secondary;
        var named = VehicleLabels.TryGetValue(record.ServerId, out var known) && known.Model == model;

        record.VehicleModel = named ? known.Name : string.Empty;
        record.VehicleLabel = named ? known.Label : "Unknown vehicle";
    }

    // The suspect's own client names the model it is driving; the server keeps it only for the model it can see.
    private static void OnVehicleReport([FromSource] Player source, int model, string name, string label)
    {
        var serverId = source.Handle;

        if (string.IsNullOrWhiteSpace(label) || label.Length > 64 || (name?.Length ?? 0) > 64 || Targets.PedOf(serverId) is not { } ped)
        {
            return;
        }

        var vehicle = Native.GetVehiclePedIsIn(ped, false);

        if (vehicle != 0 && unchecked((int)(uint)Native.GetEntityModel(vehicle)) == model)
        {
            VehicleLabels[serverId] = (model, (name ?? string.Empty).Trim(), label.Trim());
        }
    }

    // A character who logged off wanted is back: every on-duty officer hears about it, with a blip where they were last seen.
    private static void AlertReturned(Heat record)
    {
        var suspect = record.ServerId;
        var name = Name(suspect);
        var at = record.LastKnown;

        foreach (var player in ConnectedPlayers.All())
        {
            if (player.ServerId != suspect && IsPolice(player.ServerId))
            {
                API.EmitClient(player.ServerId, WantedEvents.Returned, suspect, name, record.Stars, at.X, at.Y, at.Z);
            }
        }
    }

    private static void Dispatch(Heat record, WantedCrime kind, Vector3 coords)
    {
        var suspect = record.ServerId;
        var name = Name(suspect);

        foreach (var player in ConnectedPlayers.All())
        {
            if (player.ServerId == suspect || !IsPolice(player.ServerId))
            {
                continue;
            }

            API.EmitClient(player.ServerId, WantedEvents.Dispatch, suspect, name, (int)kind, coords.X, coords.Y, coords.Z, record.Stars);
        }
    }

    // ND_Core finished loading a character (through wanted_bridge.lua, which already read the saved row).
    // Heat still held in memory for that character is newer than the database, so it wins.
    private static void OnCharacterLoaded(int serverId, int charId, bool saved, float heat, float x, float y, float z, string? reason = null)
    {
        if (serverId <= 0 || charId <= 0 || !Native.DoesPlayerExist(Targets.Id(serverId)))
        {
            return;
        }

        Detach(serverId, save: true);

        // Anything picked up before a character was chosen belonged to nobody.
        Heats.Remove(-serverId);

        if (!Heats.TryGetValue(charId, out var record))
        {
            record = new Heat { Key = charId, CharId = charId };
            Heats[charId] = record;

            if (saved)
            {
                record.Score = Math.Clamp(heat, 0f, MaxHeat);
                record.LastKnown = new Vector3(x, y, z);
                record.Reason = reason ?? string.Empty;
            }
        }

        // Stars come back on, and the evade timer starts again from the moment they are back in town.
        record.ServerId = serverId;
        record.LastCrimeAt = Now();
        record.NextDecayAt = 0;
        record.Published = false;

        KeyOf[serverId] = charId;

        Publish(record);

        if (record.Stars > 0)
        {
            AlertReturned(record);
            Log.Info($"[Wanted] {Name(serverId)} ({serverId}) loaded character {charId}, who is still wanted at {record.Stars} star(s).");
        }
    }

    private static void OnCharacterUnloaded(int serverId, int charId)
    {
        if (charId > 0 && Heats.TryGetValue(charId, out var record))
        {
            Save(record, online: false);
        }

        if (serverId > 0 && KeyOf.TryGetValue(serverId, out var key) && key == charId)
        {
            Detach(serverId, save: false);
        }
    }

    // The player stops using their record. A character's record stays in memory, frozen, until they come back.
    private static void Detach(int serverId, bool save)
    {
        if (!KeyOf.TryGetValue(serverId, out var key))
        {
            return;
        }

        KeyOf.Remove(serverId);

        if (!Heats.TryGetValue(key, out var record))
        {
            return;
        }

        if (save)
        {
            Save(record, online: false);
        }

        record.ServerId = 0;

        if (record.CharId == 0)
        {
            Heats.Remove(key);
        }

        if (Native.DoesPlayerExist(Targets.Id(serverId)))
        {
            ServerStateBags.SetPlayer(serverId, PlayerStateKeys.Wanted, 0);
        }
    }

    // online: null means "is a player on this record right now". Detach and unload pass false, because they
    // save just before the player lets go of the record.
    private static void Save(Heat record, bool? online = null)
    {
        if (record.CharId <= 0)
        {
            return;
        }

        record.Dirty = false;

        NativeFixer.EmitLocal(
            WantedEvents.Save,
            record.CharId,
            record.Score,
            record.Stars,
            record.LastKnown.X,
            record.LastKnown.Y,
            record.LastKnown.Z,
            record.Stars > 0 ? record.Reason : string.Empty,
            online ?? record.ServerId > 0,
            record.VehicleModel,
            record.VehicleLabel,
            record.VehiclePlate,
            record.VehiclePrimary,
            record.VehicleSecondary,
            record.Spotted);

        record.Spotted = false;
    }

    private static void Tick()
    {
        var enabled = Enabled;

        if (enabled != _wasEnabled)
        {
            _wasEnabled = enabled;
            ShareEnabled(enabled);
            OnSettingsChanged();
        }

        if (!enabled)
        {
            return;
        }

        var now = Now();
        var evadeMs = Math.Max(0, ServerConfig.Value(WantedSettings.EvadeSeconds)) * 1000;
        var decayMs = Math.Max(1, ServerConfig.Value(WantedSettings.DecaySeconds)) * 1000;

        List<int>? gone = null;
        List<long>? idle = null;

        foreach (var record in Heats.Values)
        {
            if (record.ServerId == 0)
            {
                // Offline characters keep their heat; ones with nothing left to remember are let go once saved.
                if (record.Score <= 0f && !record.Dirty)
                {
                    (idle ??= []).Add(record.Key);
                }

                continue;
            }

            if (!Native.DoesPlayerExist(Targets.Id(record.ServerId)))
            {
                (gone ??= []).Add(record.ServerId);
                continue;
            }

            if (record.Stars == 0)
            {
                // Heat below one star just cools off quietly.
                if (record.Score > 0f && now - record.LastCrimeAt > evadeMs)
                {
                    record.Score = 0f;
                    record.Dirty = true;
                }

                continue;
            }

            SpotByNearbyPlayers(record);

            var quietSince = Math.Max(record.LastSeenAt, record.LastCrimeAt);

            if (now - quietSince < evadeMs)
            {
                record.NextDecayAt = 0;
                continue;
            }

            if (record.NextDecayAt == 0)
            {
                record.NextDecayAt = now;
            }

            if (now < record.NextDecayAt)
            {
                continue;
            }

            // One level at a time, rather than wiping everything once out of sight.
            record.Score = StarThresholds[record.Stars - 1];
            record.NextDecayAt = now + decayMs;
            record.Dirty = true;

            Publish(record);

            if (record.Stars == 0)
            {
                Log.Info($"[Wanted] {Name(record.ServerId)} ({record.ServerId}{CharText(record)}) lost the police.");
                Save(record);
            }
        }

        if (gone is not null)
        {
            foreach (var serverId in gone)
            {
                Forget(serverId);
            }
        }

        if (idle is not null)
        {
            foreach (var key in idle)
            {
                Heats.Remove(key);
            }
        }

        ExpireIncidents(now);

        if (++_ticks % BroadcastEveryTicks == 0)
        {
            BroadcastSuspects(now);
        }

        var fullSave = _ticks % SaveEveryTicks == 0;
        var liveSave = _ticks % LiveSaveEveryTicks == 0;

        if (fullSave || liveSave)
        {
            foreach (var record in Heats.Values)
            {
                if ((fullSave && record.Dirty) || (liveSave && record.ServerId > 0 && record.Stars > 0))
                {
                    Save(record);
                }
            }
        }
    }

    // Any other real player close enough to be a witness keeps the suspect's last-known position fresh.
    private static void SpotByNearbyPlayers(Heat record)
    {
        var range = ServerConfig.Value(WantedSettings.WitnessRange);

        foreach (var player in ConnectedPlayers.All())
        {
            if (player.ServerId != record.ServerId && Near(player.ServerId, record.ServerId, range, out var coords))
            {
                Spot(record, coords);
                return;
            }
        }
    }

    // Every on-duty officer gets the whole list, so their blips match the server and nothing is left behind.
    private static void BroadcastSuspects(int now)
    {
        var rows = new List<string>();

        foreach (var record in Heats.Values)
        {
            if (record.Stars == 0 || record.ServerId == 0)
            {
                continue;
            }

            var locked = now - record.LastSeenAt < LockMs;
            var coords = record.LastKnown;

            if (locked && Targets.PedOf(record.ServerId) is { } ped)
            {
                coords = Native.GetEntityCoords(ped);
            }

            rows.Add(WantedSuspect.Format(record.ServerId, record.Stars, coords.X, coords.Y, coords.Z, locked, Name(record.ServerId)));
        }

        var payload = rows.ToArray();

        foreach (var player in ConnectedPlayers.All())
        {
            var police = IsPolice(player.ServerId);

            if (police)
            {
                if (rows.Count > 0 || PoliceShown.Contains(player.ServerId))
                {
                    API.EmitClient(player.ServerId, WantedEvents.Suspects, payload);
                }

                if (rows.Count > 0)
                {
                    PoliceShown.Add(player.ServerId);
                }
                else
                {
                    PoliceShown.Remove(player.ServerId);
                }
            }
            else if (PoliceShown.Remove(player.ServerId))
            {
                // Just went off duty: clear their map.
                API.EmitClient(player.ServerId, WantedEvents.Suspects, Array.Empty<string>());
            }
        }
    }

    private static void OnDutyChanged(int serverId)
    {
        if (!Native.DoesPlayerExist(Targets.Id(serverId)))
        {
            return;
        }

        var police = Enabled && IsPolice(serverId);

        ServerStateBags.SetPlayer(serverId, PlayerStateKeys.LeoOnDuty, police);

        // Officers never carry stars.
        if (police && Active(serverId) is { Stars: > 0 } record)
        {
            record.Score = 0f;
            record.Dirty = true;
            Publish(record);
        }
    }

    private static void OnSettingsChanged()
    {
        var enabled = Enabled;

        foreach (var player in ConnectedPlayers.All())
        {
            ServerStateBags.SetPlayer(player.ServerId, PlayerStateKeys.LeoOnDuty, enabled && IsPolice(player.ServerId));

            // Turning the system off hides the stars but keeps every warrant, so turning it back on restores them.
            ServerStateBags.SetPlayer(player.ServerId, PlayerStateKeys.Wanted, enabled ? StarsOf(player.ServerId) : 0);
        }
    }

    // /clearwanted [id]: the console, staff, or an on-duty officer. No id means yourself.
    private static void OnClearCommand([FromSource] int source, [FromRawCommand] string raw)
    {
        if (!MayManage(source))
        {
            Reply(source, "You must be on duty as police, or staff, to clear a wanted level.");
            return;
        }

        if (Target(source, raw) is not int target)
        {
            Reply(source, "Usage: /clearwanted [server id]");
            return;
        }

        SetStars(target, 0, string.Empty);

        Log.Info($"[Wanted] {Who(source)} cleared the wanted level of {Name(target)} ({target}).");
        Reply(source, $"Cleared the wanted level of {Name(target)}.");
    }

    // /checkwanted [id]: the warrant on one player, for on-duty police, staff and the console.
    private static void OnCheckCommand([FromSource] int source, [FromRawCommand] string raw)
    {
        if (!MayManage(source))
        {
            Reply(source, "You must be on duty as police, or staff, to check a wanted level.");
            return;
        }

        if (Target(source, raw) is not int target)
        {
            Reply(source, "Usage: /checkwanted [server id]");
            return;
        }

        Reply(source, Describe(target, Active(target), Now()));
    }

    // /wantedlist: every wanted player online.
    private static void OnListCommand([FromSource] int source, [FromRawCommand] string raw)
    {
        if (!MayManage(source))
        {
            Reply(source, "You must be on duty as police, or staff, to see the wanted list.");
            return;
        }

        var now = Now();
        var lines = 0;

        foreach (var record in Heats.Values.Where(r => r.ServerId > 0 && r.Stars > 0).OrderByDescending(r => r.Stars))
        {
            Reply(source, Describe(record.ServerId, record, now));
            lines++;
        }

        if (lines == 0)
        {
            Reply(source, "Nobody online is wanted.");
        }
    }

    private static string Describe(int serverId, Heat? record, int now)
    {
        var character = record is { CharId: > 0 } ? $", character {record.CharId}" : string.Empty;

        if (record is null || record.Stars == 0)
        {
            return $"{Name(serverId)} ({serverId}{character}): not wanted.";
        }

        var state = now - record.LastSeenAt < LockMs
            ? "in sight of police"
            : $"last seen {Math.Max(0, (now - Math.Max(record.LastSeenAt, record.LastCrimeAt)) / 1000)}s ago";

        var where = record.LastKnown == default ? string.Empty : $" near {record.LastKnown.X:0}, {record.LastKnown.Y:0}";

        return $"{Name(serverId)} ({serverId}{character}): {record.Stars} star(s), heat {record.Score:0}, {state}{where}.";
    }

    // /setwanted <id> <stars>: the console or staff, for testing and for admin scenes.
    private static void OnSetCommand([FromSource] int source, [FromRawCommand] string raw)
    {
        if (source != 0 && !ServerPermissions.IsPlayerAllowed(Targets.Id(source), Global.Staff))
        {
            Reply(source, "Only staff can set a wanted level.");
            return;
        }

        var args = Args(raw);

        if (args.Length < 3
            || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var target)
            || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var stars)
            || !Native.DoesPlayerExist(Targets.Id(target)))
        {
            Reply(source, "Usage: /setwanted <server id> <0-5>");
            return;
        }

        if (!Enabled)
        {
            Reply(source, "The wanted system is off (vMenu.Enhanced.Wanted.Enabled).");
            return;
        }

        stars = Math.Clamp(stars, 0, 5);

        SetStars(target, stars, stars > 0 ? (source == 0 ? "set by the console" : $"set by staff ({Name(source)})") : string.Empty);

        Log.Info($"[Wanted] {Who(source)} set {Name(target)} ({target}) to {stars} star(s).");
        Reply(source, $"{Name(target)} now has {stars} star(s).");
    }

    private static void SetStars(int serverId, int stars, string reason)
    {
        var record = Get(serverId);
        var before = record.Stars;

        record.Reason = reason;

        record.Score = StarThresholds[stars];
        record.LastCrimeAt = Now();
        record.NextDecayAt = 0;
        record.Dirty = true;

        if (Targets.PedOf(serverId) is { } ped)
        {
            Spot(record, Native.GetEntityCoords(ped));
        }

        Publish(record);
        Charged(record, before, 0);
        Save(record);
    }

    private static int? Target(int source, string raw)
    {
        var args = Args(raw);
        var target = args.Length > 1 && int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : source;

        return target > 0 && Native.DoesPlayerExist(Targets.Id(target)) ? target : null;
    }

    private static bool MayManage(int source) =>
        source == 0 || IsPolice(source) || ServerPermissions.IsPlayerAllowed(Targets.Id(source), Global.Staff);

    private static string Who(int source) => source == 0 ? "The console" : Name(source);

    private static void Reply(int source, string message)
    {
        if (source == 0)
        {
            Log.Info("[Wanted] " + message);
            return;
        }

        API.EmitClient(source, "chat:addMessage", new Dictionary<string, object>
        {
            ["args"] = new[] { "^4Dispatch", message },
        });
    }

    private static string[] Args(string? raw) =>
        (raw ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static void Publish(Heat record)
    {
        var stars = Stars(record.Score);

        if (stars == record.Stars && record.Published)
        {
            return;
        }

        var changed = stars != record.Stars;

        record.Stars = stars;

        if (changed && record.CharId > 0)
        {
            Save(record);
        }

        if (record.ServerId <= 0)
        {
            return;
        }

        record.Published = true;

        ServerStateBags.SetPlayer(record.ServerId, PlayerStateKeys.Wanted, Enabled ? stars : 0);
    }

    private static int Stars(float score)
    {
        for (var stars = StarThresholds.Length - 1; stars > 0; stars--)
        {
            if (score >= StarThresholds[stars])
            {
                return stars;
            }
        }

        return 0;
    }

    private static Heat? Active(int serverId) =>
        KeyOf.TryGetValue(serverId, out var key) && Heats.TryGetValue(key, out var record) ? record : null;

    // The record a player's crimes go on: their character's if ND_Core loaded one, otherwise one for this connection.
    private static Heat Get(int serverId)
    {
        if (Active(serverId) is { } record)
        {
            return record;
        }

        long key = -serverId;

        record = new Heat { Key = key, ServerId = serverId };
        Heats[key] = record;
        KeyOf[serverId] = key;

        return record;
    }

    // Both players exist, share a routing bucket, and are within range of each other, by the server's own positions.
    private static bool Near(int a, int b, float range, out Vector3 bCoords)
    {
        bCoords = default;

        if (Targets.PedOf(a) is not { } pedA || Targets.PedOf(b) is not { } pedB)
        {
            return false;
        }

        if (Native.GetPlayerRoutingBucket(Targets.Id(a)) != Native.GetPlayerRoutingBucket(Targets.Id(b)))
        {
            return false;
        }

        bCoords = Native.GetEntityCoords(pedB);

        return Vector3.Distance(Native.GetEntityCoords(pedA), bCoords) <= range;
    }

    private static bool TakeCooldown(long key, int cooldownMs)
    {
        var now = Now();

        if (Cooldowns.TryGetValue(key, out var at) && now - at < cooldownMs)
        {
            return false;
        }

        Cooldowns[key] = now;

        if (Cooldowns.Count > 4096)
        {
            PruneCooldowns(now);
        }

        return true;
    }

    private static void PruneCooldowns(int now)
    {
        var stale = new List<long>();

        foreach (var (key, at) in Cooldowns)
        {
            if (now - at > CarjackCooldownMs)
            {
                stale.Add(key);
            }
        }

        foreach (var key in stale)
        {
            Cooldowns.Remove(key);
        }
    }

    private static bool TakeWitnessAllowance(int witness)
    {
        var now = Environment.TickCount;
        var burst = WitnessBursts.For(witness, now, WitnessBurstWindowMs);

        if (burst.Count >= WitnessBurstAllowance)
        {
            return false;
        }

        burst.Add(now);

        return true;
    }

    private static void Forget(int serverId)
    {
        // Saving here covers a crash or a drop that ND_Core never reported as an unload.
        Detach(serverId, save: true);
        LastSighting.Remove(serverId);
        VehicleLabels.Remove(serverId);
        PoliceShown.Remove(serverId);
        WitnessBursts.Forget(serverId);
    }

    private static void OnPlayerDropped([FromSource] int source, string? reason = null)
    {
        if (source > 0)
        {
            Forget(source);
        }
    }

    private static string Name(int serverId)
    {
        var name = Native.GetPlayerName(Targets.Id(serverId));

        return string.IsNullOrWhiteSpace(name) ? $"#{serverId}" : name;
    }

    private static string CharText(Heat record) => record.CharId > 0 ? $", character {record.CharId}" : string.Empty;

    private static string Describe(WantedCrime kind) => kind switch
    {
        WantedCrime.Shots => "shots fired",
        WantedCrime.Carjack => "carjacking",
        WantedCrime.Assault => "assault",
        WantedCrime.AssaultPolice => "assault on an officer",
        _ => "crime",
    };

    private static int Now() => Native.GetGameTimer();

    private static int? Sender(MessagePackBuffer? sender)
    {
        if (sender is null)
        {
            return null;
        }

        if (Read<string>(sender) is string text)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
        }

        return TryNumber(sender, out var number) && number > 0 ? (int)number : null;
    }

    private static bool TryNumber(Dictionary<string, MessagePackBuffer> fields, string name, out double value)
    {
        value = 0;

        return fields.TryGetValue(name, out var field) && TryNumber(field, out value);
    }

    private static bool TryNumber(MessagePackBuffer field, out double value)
    {
        try
        {
            value = field.DeserializeTo<double>(true);

            return double.IsFinite(value);
        }
        catch (Exception)
        {
            value = 0;

            return false;
        }
    }

    private static T? Read<T>(MessagePackBuffer value)
        where T : class
    {
        try
        {
            return value.DeserializeTo<T>(true);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed class Incident
    {
        public int Id { get; init; }

        public long RecordKey { get; init; }

        public int Suspect { get; init; }

        public int Victim { get; init; }

        public Vector3 Coords { get; init; }

        public int ExpiresAt { get; init; }

        public HashSet<int> Callers { get; } = [];
    }

    private sealed class Heat
    {
        public long Key { get; init; }

        // 0 when the record belongs to a connection rather than an ND_Core character.
        public int CharId { get; init; }

        // 0 while the character is offline.
        public int ServerId { get; set; }

        public float Score { get; set; }

        public int Stars { get; set; }

        public bool Published { get; set; }

        public bool Dirty { get; set; }

        public bool OutfitBoostUsed { get; set; }

        public Vector3 LastKnown { get; set; }

        // What put the current stars on, for the department panel. Empty once the stars are gone.
        public string Reason { get; set; } = string.Empty;

        // The vehicle at the last sighting. Empty label means on foot.
        public string VehicleModel { get; set; } = string.Empty;

        public string VehicleLabel { get; set; } = string.Empty;

        public string VehiclePlate { get; set; } = string.Empty;

        public int VehiclePrimary { get; set; } = -1;

        public int VehicleSecondary { get; set; } = -1;

        // Set when a real player saw the suspect since the last save, so the panel can tell "last seen" from "still online".
        public bool Spotted { get; set; }

        public int LastCrimeAt { get; set; }

        public int LastSeenAt { get; set; }

        public int NextDecayAt { get; set; }
    }
}
