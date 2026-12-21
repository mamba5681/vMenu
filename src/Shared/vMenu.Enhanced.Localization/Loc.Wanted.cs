namespace vMenu.Enhanced.Localization;

public static partial class Loc
{
    public static class Wanted
    {
        [English("~b~Dispatch~s~: ~y~{player}~s~ ({stars}★), {crime}.")]
        public const string Dispatch = "wanted.dispatch";

        [English("~r~Wanted {stars}★~s~ for {crime}.")]
        public const string Charged = "wanted.charged";

        [English("~r~Wanted {stars}★~s~, set by staff.")]
        public const string ChargedByStaff = "wanted.charged.staff";

        [English("~b~Dispatch~s~: wanted suspect ~y~{player}~s~ ({stars}★) is back in the city.")]
        public const string Returned = "wanted.returned";

        [English("YOU WERE ASSAULTED")]
        public const string ReportVictimTitle = "wanted.report.victim.title";

        [English("ASSAULT NEARBY")]
        public const string ReportWitnessTitle = "wanted.report.witness.title";

        [English("SHOTS FIRED NEARBY")]
        public const string ReportShotsTitle = "wanted.report.shots.title";

        [English("Call 911? The call goes to dispatch with the suspect and where it happened.")]
        public const string ReportText = "wanted.report.text";

        [English("Call 911")]
        public const string ReportCallButton = "wanted.report.call";

        [English("Ignore")]
        public const string ReportIgnoreButton = "wanted.report.ignore";

        [English("~b~911~s~: your call went through to dispatch.")]
        public const string ReportPlaced = "wanted.report.placed";

        [English("shots fired")]
        public const string CrimeShots = "wanted.crime.shots";

        [English("carjacking")]
        public const string CrimeCarjack = "wanted.crime.carjack";

        [English("assault")]
        public const string CrimeAssault = "wanted.crime.assault";

        [English("~r~officer assaulted~s~")]
        public const string CrimeAssaultPolice = "wanted.crime.assaultpolice";

        [English("Dispatch: {player}")]
        public const string DispatchBlip = "wanted.blip.dispatch";

        [English("Suspect: {player} ({stars}★)")]
        public const string SuspectBlip = "wanted.blip.suspect";

        [English("Last seen: {player} ({stars}★)")]
        public const string LastSeenBlip = "wanted.blip.lastseen";
    }
}
