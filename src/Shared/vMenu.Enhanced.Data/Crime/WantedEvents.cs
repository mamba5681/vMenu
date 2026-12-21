namespace vMenu.Enhanced.Data.Crime;

public static class WantedEvents
{
    // Client to server: (suspectServerId, WantedCrime, suspectMasked). Sent by a witness, never by the suspect, so a
    // suspect cannot hide their own crime by not reporting it. The server checks distance and routing bucket.
    public const string ReportWitness = "vMenu.Enhanced:Wanted:Witness";

    // Client to server, from on-duty police only: comma separated server ids of the wanted players this
    // officer has a clear line of sight to right now.
    public const string ReportSighting = "vMenu.Enhanced:Wanted:Sighting";

    // Client to server, from a wanted player: their outfit just changed.
    public const string ReportOutfit = "vMenu.Enhanced:Wanted:Outfit";

    // Server only, from wanted_bridge.lua: (serverId, charid, hasSavedRow, heat, lastX, lastY, lastZ, reason).
    public const string CharacterLoaded = "vMenu.Enhanced:Wanted:CharacterLoaded";

    // Client to server, from a wanted player in a vehicle: (model hash, spawn name, display label). The server only keeps the label
    // while it matches the model of the vehicle it can see the player in.
    public const string ReportVehicle = "vMenu.Enhanced:Wanted:Vehicle";

    // Server to on-duty police, when a character who is still wanted loads in: (suspectServerId, name, stars, x, y, z).
    public const string Returned = "vMenu.Enhanced:Wanted:Returned";

    // Server to the victim and nearby players of an assault: (incidentId, isVictim, seconds, x, y, z). Assault only
    // gives stars once one of them calls it in.
    public const string ReportPrompt = "vMenu.Enhanced:Wanted:ReportPrompt";

    // Server to everyone who still has that prompt: (incidentId). Somebody called, or it ran out.
    public const string ReportClose = "vMenu.Enhanced:Wanted:ReportClose";

    // Client to server, from somebody holding a prompt: (incidentId, street). The street is only text for the call.
    public const string ReportCall = "vMenu.Enhanced:Wanted:ReportCall";

    // Server only, to wanted_bridge.lua: (suspectCharId, suspectName, crime, x, y, z, callerCharId, callerName,
    // callerIsVictim, street, stars). Written to the CAD's cad_calls table when it exists.
    public const string CadCall = "vMenu.Enhanced:Wanted:CadCall";

    // Server only, from wanted_aop.lua: (aopName, areas, marginMetres). See WantedAop for the areas text.
    public const string Aop = "vMenu.Enhanced:Wanted:Aop";

    // Server only, from wanted_bridge.lua: (serverId, charid).
    public const string CharacterUnloaded = "vMenu.Enhanced:Wanted:CharacterUnloaded";

    // Server only, to wanted_bridge.lua: (charid, heat, stars, lastX, lastY, lastZ, reason, online, vehicleModel,
    // vehicleLabel, plate, primaryColour, secondaryColour, spotted). vehicleLabel is empty on foot. Written to
    // MariaDB's character_heat table, which the department web panel reads for its dispatch map.
    public const string Save = "vMenu.Enhanced:Wanted:Save";

    // Server to on-duty police: (suspectServerId, name, crime, x, y, z, stars).
    public const string Dispatch = "vMenu.Enhanced:Wanted:Dispatch";

    // Server to the suspect, when their stars go up: (WantedCrime, stars). Crime 0 means staff set the level.
    public const string Charged = "vMenu.Enhanced:Wanted:Charged";

    // Server to on-duty police: rows from WantedSuspect.Format, the whole list each time.
    public const string Suspects = "vMenu.Enhanced:Wanted:Suspects";
}

public enum WantedCrime
{
    Shots = 1,
    Carjack = 2,
    Assault = 3,
    AssaultPolice = 4,
}

// One row of the suspect list. The name goes last so it can hold the separator.
public static class WantedSuspect
{
    private const char Separator = '|';

    public static string Format(int serverId, int stars, float x, float y, float z, bool locked, string name) =>
        string.Join(
            Separator,
            serverId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            stars.ToString(System.Globalization.CultureInfo.InvariantCulture),
            x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
            y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
            z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
            locked ? "1" : "0",
            name);

    public static bool TryParse(string row, out int serverId, out int stars, out float x, out float y, out float z, out bool locked, out string name)
    {
        serverId = stars = 0;
        x = y = z = 0f;
        locked = false;
        name = string.Empty;

        var parts = row.Split(Separator, 7);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var integer = System.Globalization.NumberStyles.Integer;
        var real = System.Globalization.NumberStyles.Float;

        if (parts.Length != 7
            || !int.TryParse(parts[0], integer, culture, out serverId)
            || !int.TryParse(parts[1], integer, culture, out stars)
            || !float.TryParse(parts[2], real, culture, out x)
            || !float.TryParse(parts[3], real, culture, out y)
            || !float.TryParse(parts[4], real, culture, out z))
        {
            return false;
        }

        locked = parts[5] == "1";
        name = parts[6];

        return true;
    }
}
