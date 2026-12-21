-- ND_Core bridge for vMenu's death screen (vMenu.Enhanced.Death.*), Legacy build.
--  * When vMenu gets a player up (their own respawn or revive, /adrev or /adres), ND_Core's "dead" metadata is cleared,
--    so the character isn't saved as dead.
--  * A character who logged off dead is put down again on load, with the time since they died already counted.
-- ND_Core's own client sets the "dead" metadata when a player dies (ND:playerEliminated).

local ALIVE = 'vMenu.Enhanced:Death:Alive'
local LOADED_DEAD = 'vMenu.Enhanced:Death:LoadedDead'

local function enabled()
    return GetConvar('vMenu.Enhanced.Death.Enabled', 'true') ~= 'false'
end

local function ndPlayer(src)
    if GetResourceState('ND_Core') ~= 'started' then return nil end
    local ok, player = pcall(function() return exports.ND_Core:getPlayer(src) end)
    if ok and type(player) == 'table' then return player end
    return nil
end

AddEventHandler(ALIVE, function(src)
    if GetInvokingResource() ~= nil and GetInvokingResource() ~= GetCurrentResourceName() then return end
    local player = ndPlayer(tonumber(src))
    if player and player.metadata and player.metadata.dead then
        player.setMetadata({ dead = false, deathInfo = false })
    end
end)

AddEventHandler('ND:characterLoaded', function(character)
    if not enabled() or type(character) ~= 'table' or not character.source then return end
    local metadata = character.metadata or {}
    if not metadata.dead then return end

    local info = type(metadata.deathInfo) == 'table' and metadata.deathInfo or {}
    local died = tonumber(info.timestamp)
    local seconds = died and math.max(0, os.time() - died) or 0

    TriggerEvent(LOADED_DEAD, character.source, seconds)
end)
