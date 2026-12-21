-- Area of play (AOP) for the vMenu wanted system. Wanted stars are only given for crimes inside the current AOP,
-- or within the margin around it, so players far outside the roleplay area don't show up as wanted suspects.
--
-- Where the AOP name comes from, first match wins:
--   1. setr vMenu.Enhanced.Wanted.Aop "Sandy Shores"       (server.cfg or the server console, any time)
--   2. GlobalState.aop / AOP / currentAOP / currentAop      (set by most AOP scripts)
--   3. exports.<resource>:getAOP() on your HUD / AOP resource (sarp_hud is found by itself). Name another with
--      setr vMenu.Enhanced.Wanted.AopResource "YourHudFolder"; without it SimpleHUD, ModernHUD and the other
--      names in AOP_RESOURCES are tried.
-- With none of these, or an AOP called "Statewide", stars work everywhere as before.
--
-- setr vMenu.Enhanced.Wanted.AopMargin 400   -- metres around the AOP that still count (default 400)
--
-- An AOP name is matched against the areas below by the words in it, so "Sandy Shores & Grapeseed" covers both,
-- and "Blaine County" covers all of Blaine County. Add your own areas here if your AOP names differ. An AOP name
-- that matches nothing is treated as statewide, and the console says so.

local AOP_EVENT = 'vMenu.Enhanced:Wanted:Aop'
local DEFAULT_MARGIN = 400.0

local AOP_RESOURCES = { 'sarp_hud', 'SimpleHUD', 'ModernHUD', 'aop', 'AOP', 'Badger-AOP', 'BadgerAOP', 'fax-aop', 'nd_aop', 'aopsystem' }
local AOP_EXPORTS = { 'getAOP', 'GetAOP', 'getAop', 'GetAop', 'getCurrentAOP', 'GetCurrentAOP' }
local AOP_STATE_KEYS = { 'hud_aop', 'aop', 'AOP', 'currentAOP', 'currentAop', 'CurrentAOP' }

-- Any of these words in the AOP name means the whole map.
local STATEWIDE = { 'statewide', 'state wide', 'san andreas', 'whole map', 'full map', 'everywhere' }

-- Circles are { x, y, radius }, boxes are { box = { minX, minY, maxX, maxY } }. World coordinates, metres.
local AREAS = {
    { names = { 'los santos', 'city', 'ls county' }, shapes = { { box = { -3800, -4100, 3000, 1300 } } } },
    { names = { 'blaine' }, shapes = { { box = { -4000, 1100, 4500, 8000 } } } },
    { names = { 'sandy' }, shapes = { { 1800, 3700, 900 } } },
    { names = { 'grapeseed' }, shapes = { { 2000, 4800, 700 } } },
    { names = { 'paleto' }, shapes = { { -150, 6350, 900 } } },
    { names = { 'harmony' }, shapes = { { 600, 2700, 600 } } },
    { names = { 'senora', 'desert' }, shapes = { { 1500, 2900, 1300 } } },
    { names = { 'alamo' }, shapes = { { 700, 4000, 1100 } } },
    { names = { 'chiliad' }, shapes = { { 500, 5600, 1000 } } },
    { names = { 'zancudo' }, shapes = { { -2200, 3000, 900 } } },
    { names = { 'chumash' }, shapes = { { -3150, 1100, 700 } } },
    { names = { 'vinewood' }, shapes = { { 300, 500, 900 } } },
    { names = { 'vespucci' }, shapes = { { -1200, -1400, 600 } } },
    { names = { 'del perro' }, shapes = { { -1500, -700, 600 } } },
    { names = { 'rockford' }, shapes = { { -800, -150, 600 } } },
    { names = { 'downtown', 'mission row', 'pillbox' }, shapes = { { 200, -800, 800 } } },
    { names = { 'davis', 'south los santos', 'south ls', 'strawberry' }, shapes = { { 100, -1700, 700 } } },
    { names = { 'la mesa', 'east los santos', 'east ls' }, shapes = { { 900, -1300, 700 } } },
    { names = { 'mirror park' }, shapes = { { 1150, -600, 500 } } },
    { names = { 'airport', 'lsia' }, shapes = { { -1200, -2800, 900 } } },
    { names = { 'port', 'docks', 'terminal', 'elysian' }, shapes = { { 900, -3000, 800 } } },
    { names = { 'cayo' }, shapes = { { 4900, -5100, 1500 } } },
}

local function convar(name, fallback)
    local value = GetConvar(name, fallback or ''):gsub('^"(.*)"$', '%1')
    return value
end

local function currentAopName()
    local fromConvar = convar('vMenu.Enhanced.Wanted.Aop', '')
    if fromConvar ~= '' then return fromConvar end

    for _, key in ipairs(AOP_STATE_KEYS) do
        local value = GlobalState[key]
        if type(value) == 'string' and value ~= '' then return value end
        if type(value) == 'table' and type(value.name or value.aop) == 'string' then return value.name or value.aop end
    end

    local resources = AOP_RESOURCES
    local named = convar('vMenu.Enhanced.Wanted.AopResource', '')
    if named ~= '' then resources = { named } end

    for _, resource in ipairs(resources) do
        if GetResourceState(resource) == 'started' then
            for _, export in ipairs(AOP_EXPORTS) do
                local ok, value = pcall(function() return exports[resource][export]() end)
                if ok and type(value) == 'string' and value ~= '' then return value end
            end
        end
    end

    return ''
end

local function areasFor(name)
    local lower = name:lower()
    if lower == '' then return '', true end

    for _, word in ipairs(STATEWIDE) do
        if lower:find(word, 1, true) then return '', true end
    end

    local parts = {}
    for _, area in ipairs(AREAS) do
        for _, word in ipairs(area.names) do
            if lower:find(word, 1, true) then
                for _, shape in ipairs(area.shapes) do
                    if shape.box then
                        parts[#parts + 1] = ('b,%d,%d,%d,%d'):format(shape.box[1], shape.box[2], shape.box[3], shape.box[4])
                    else
                        parts[#parts + 1] = ('c,%d,%d,%d'):format(shape[1], shape[2], shape[3])
                    end
                end
                break
            end
        end
    end

    return table.concat(parts, ';'), #parts > 0
end

local lastName, lastMargin, warned = nil, nil, {}

local function publish(force)
    local name = currentAopName()
    local margin = tonumber(convar('vMenu.Enhanced.Wanted.AopMargin', tostring(DEFAULT_MARGIN))) or DEFAULT_MARGIN
    if not force and name == lastName and margin == lastMargin then return end
    lastName, lastMargin = name, margin

    local areas, known = areasFor(name)
    if not known and not warned[name] then
        warned[name] = true
        print(('^3[vMenu wanted] AOP "%s" matches no area in server/wanted_aop.lua, so wanted stars work everywhere. Add it to AREAS there.^7'):format(name))
    end

    TriggerEvent(AOP_EVENT, name, areas, margin + 0.0)
end

CreateThread(function()
    -- vMenu's C# side registers a moment after this file loads, so the first send waits for it, and a full resend
    -- every 30 s covers a vMenu that restarted on its own.
    Wait(3000)
    local ticks = 0
    while true do
        publish(ticks % 6 == 0)
        ticks = ticks + 1
        Wait(5000)
    end
end)
