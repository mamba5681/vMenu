namespace vMenu.Enhanced.Data.Deaths;

// (Legacy) Events of the death screen.
public static class DeathScreenEvents
{
    // Client to server: the local player just died. No arguments; the server keeps its own clock.
    public const string Died = "vMenu.Enhanced:Death:Died";

    // Client to server: the player asks to respawn (true) or revive (false) once their timer is up. The server checks the time.
    public const string Request = "vMenu.Enhanced:Death:Request";

    // Server to client: get up now. (respawnAtHospital). Sent for an allowed request and for /adrev and /adres.
    public const string Apply = "vMenu.Enhanced:Death:Apply";

    // Server to client: you were already dead this many seconds (a character that logged off dead), so the timers carry on.
    public const string Restore = "vMenu.Enhanced:Death:Restore";

    // Server only, to death_bridge.lua: (serverId). The player is alive again, so ND_Core's "dead" metadata is cleared.
    public const string Alive = "vMenu.Enhanced:Death:Alive";

    // Server only, from death_bridge.lua: (serverId, secondsDead). A character loaded who was dead when they left.
    public const string LoadedDead = "vMenu.Enhanced:Death:LoadedDead";
}
