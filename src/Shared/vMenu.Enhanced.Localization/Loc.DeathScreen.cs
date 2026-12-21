namespace vMenu.Enhanced.Localization;

public static partial class Loc
{
    public static class DeathScreen
    {
        [English("YOU ARE DOWN")]
        public const string Title = "deathscreen.title";

        [English("Respawn in ~y~{time}~s~")]
        public const string RespawnWait = "deathscreen.respawn.wait";

        [English("Press ~g~[E]~s~ to respawn at the hospital")]
        public const string RespawnReady = "deathscreen.respawn.ready";

        [English("Revive in ~y~{time}~s~")]
        public const string ReviveWait = "deathscreen.revive.wait";

        [English("Press ~g~[G]~s~ to revive")]
        public const string ReviveReady = "deathscreen.revive.ready";

        [English("~g~You were revived.")]
        public const string Revived = "deathscreen.revived";

        [English("~g~You were taken to the hospital.")]
        public const string Respawned = "deathscreen.respawned";
    }
}
