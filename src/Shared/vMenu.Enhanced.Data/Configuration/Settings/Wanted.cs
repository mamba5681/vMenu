namespace vMenu.Enhanced.Data.Configuration.Settings;

// A wanted level driven by real players instead of NPC police. Crimes only count when another player
// sees them, the server checks every report against where the players really are, and on-duty police
// come from the duty script (see Duty.Roles), never from the client.
public static class Wanted
{
    public static readonly BoolSetting Enabled = new("vMenu.Enhanced.Wanted.Enabled")
    {
        Description =
            "Turns on the player driven wanted system. NPC police and dispatch are switched off, and the stars in the top right "
            + "come from crimes other players saw: shots fired, carjacking and hurting another player. On-duty police get "
            + "dispatch alerts and suspect blips, and stars only fade once no on-duty officer has seen the suspect for a while.",
        Default = false,
    };

    public static readonly StringSetting PoliceRole = new("vMenu.Enhanced.Wanted.PoliceRole")
    {
        Description =
            "The duty role that counts as on-duty police, as raised by the duty script with 'vMenu.Enhanced:Duty:Set' "
            + "(a player clocked on with no roles counts as every role). On-duty police get dispatch alerts and suspect blips, "
            + "never gain stars themselves, and everyone else is a civilian witness. Published as the 'isLeoOnDuty' player state bag.",
        Default = "police",
        ServerOnly = true,
    };

    public static readonly FloatSetting WitnessRange = new("vMenu.Enhanced.Wanted.WitnessRange")
    {
        Description = "How close, in metres, another player has to be, with a clear line of sight, to witness a crime.",
        Default = 75f,
    };

    public static readonly FloatSetting SightRange = new("vMenu.Enhanced.Wanted.SightRange")
    {
        Description =
            "How close, in metres, an on-duty officer has to be, with a clear line of sight, to keep a suspect locked. "
            + "While locked the suspect's stars do not fade and officers see them live on the map.",
        Default = 150f,
    };

    public static readonly IntSetting EvadeSeconds = new("vMenu.Enhanced.Wanted.EvadeSeconds")
    {
        Description = "How long a suspect has to stay out of sight of every on-duty officer, and commit no new crime, before their stars start to fade.",
        Default = 30,
    };

    public static readonly IntSetting DecaySeconds = new("vMenu.Enhanced.Wanted.DecaySeconds")
    {
        Description = "Once stars start to fade, one star is lost every this many seconds while the suspect stays out of sight.",
        Default = 20,
        ServerOnly = true,
    };

    public static readonly IntSetting ShotsHeat = new("vMenu.Enhanced.Wanted.ShotsHeat")
    {
        Description =
            "Heat for firing a gun in front of a witness. Stars come from heat: 8 = 1 star, 20 = 2, 45 = 3, 70 = 4, 100 = 5.",
        Default = 6,
        ServerOnly = true,
    };

    public static readonly IntSetting CarjackHeat = new("vMenu.Enhanced.Wanted.CarjackHeat")
    {
        Description = "Heat for pulling someone out of a vehicle in front of a witness (or the victim).",
        Default = 12,
        ServerOnly = true,
    };

    public static readonly IntSetting AssaultHeat = new("vMenu.Enhanced.Wanted.AssaultHeat")
    {
        Description = "Heat for hurting another player. Checked by the server from the game's own damage events, so it needs no witness.",
        Default = 18,
        ServerOnly = true,
    };

    public static readonly IntSetting AssaultPoliceHeat = new("vMenu.Enhanced.Wanted.AssaultPoliceHeat")
    {
        Description = "Heat for hurting an on-duty officer. The default jumps straight to 3 stars. (Not used by the Legacy build, which uses OfficerAttackSeconds.)",
        Default = 45,
        ServerOnly = true,
    };

    public static readonly FloatSetting SuppressedHearRange = new("vMenu.Enhanced.Wanted.SuppressedHearRange")
    {
        Description =
            "(Legacy) A shot from a suppressed weapon is only noticed by players within this many metres. An on-duty officer that "
            + "close counts it straight away; a civilian that close is asked whether to call 911, and it only counts if they do.",
        Default = 5f,
    };

    public static readonly IntSetting CalledShotsHeat = new("vMenu.Enhanced.Wanted.CalledShotsHeat")
    {
        Description =
            "(Legacy) Heat when a civilian calls 911 about shots they heard (a suppressed shot right next to them, or shots fired "
            + "at an officer). The default is one star.",
        Default = 8,
        ServerOnly = true,
    };

    public static readonly IntSetting OfficerAttackSeconds = new("vMenu.Enhanced.Wanted.OfficerAttackSeconds")
    {
        Description =
            "(Legacy) How long after a suspect's last hit on an on-duty officer the attack is judged. Officer still alive "
            + "(downed counts as alive): 5 stars. Officer killed in sight of other on-duty police (SightRange): 5 stars, "
            + "straight away. Officer killed with no other police in sight: no stars.",
        Default = 10,
        ServerOnly = true,
    };

    public static readonly StringSetting DownedStateKey = new("vMenu.Enhanced.Wanted.DownedStateKey")
    {
        Description =
            "(Legacy) A player state bag key your death or ambulance script sets to true while a player is downed. Only needed "
            + "when that script leaves downed players dead in the game's eyes (health 0); otherwise leave it empty.",
        Default = "",
        ServerOnly = true,
    };

    public static readonly FloatSetting PoliceWitnessMultiplier = new("vMenu.Enhanced.Wanted.PoliceWitnessMultiplier")
    {
        Description = "Heat for shots or carjacking is multiplied by this when an on-duty officer is the one who sees it.",
        Default = 3f,
        ServerOnly = true,
    };

    public static readonly FloatSetting MaskHeatMultiplier = new("vMenu.Enhanced.Wanted.MaskHeatMultiplier")
    {
        Description = "Heat from a witnessed crime is multiplied by this when the suspect wears a mask (0 to 1).",
        Default = 0.75f,
        ServerOnly = true,
    };

    public static readonly FloatSetting MaskSightMultiplier = new("vMenu.Enhanced.Wanted.MaskSightMultiplier")
    {
        Description =
            "An on-duty officer has to be this much closer (times SightRange) to lock onto a masked suspect, "
            + "because they cannot make out who it is from further away.",
        Default = 0.6f,
    };

    public static readonly FloatSetting OutfitClearance = new("vMenu.Enhanced.Wanted.OutfitClearance")
    {
        Description =
            "A wanted player who changes clothes with no other player within this many metres (and no on-duty officer "
            + "within SightRange), at least 10 seconds after they were last seen, drops one star. Once per crime spree.",
        Default = 40f,
        ServerOnly = true,
    };

    public static readonly IntSetting DispatchBlipSeconds = new("vMenu.Enhanced.Wanted.DispatchBlipSeconds")
    {
        Description = "How long the blip from a dispatch alert stays on an officer's map, in seconds.",
        Default = 30,
    };
}
