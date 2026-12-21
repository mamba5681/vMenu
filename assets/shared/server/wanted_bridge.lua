-- vMenu wanted system bridge. Part of vMenu, not a separate resource: the C# server owns every
-- wanted rule, and this file only does the two things C# cannot do cleanly, which is to hear
-- ND_Core's character events and to talk to MariaDB through oxmysql. Both are optional. Without
-- ND_Core heat is kept per session; without oxmysql it is kept in memory until vMenu restarts.
-- Heat is saved to the character_heat table, which the department web panel reads for its map.

local LOADED = 'vMenu.Enhanced:Wanted:CharacterLoaded'
local UNLOADED = 'vMenu.Enhanced:Wanted:CharacterUnloaded'
local SAVE = 'vMenu.Enhanced:Wanted:Save'

local tableReady = false
local warnedNoDatabase = false
local loggedFirstSave = false

local function enabled()
    local value = GetConvar('vMenu.Enhanced.Wanted.Enabled', 'false'):lower():gsub('"', '')
    return value == 'true' or value == '1' or value == 'yes' or value == 'on'
end

local function hasDatabase()
    return GetResourceState('oxmysql') == 'started'
end

-- One row per ND_Core character. The department web panel (mamba-web) reads this table for its dispatch
-- map, so keep it in step with sql/character_heat.sql.
local CREATE_TABLE = [[
    CREATE TABLE IF NOT EXISTS `character_heat` (
        `char_id` INT NOT NULL,
        `character_name` VARCHAR(101) NULL DEFAULT NULL,
        `heat_score` FLOAT NOT NULL DEFAULT 0,
        `stars` TINYINT UNSIGNED NOT NULL DEFAULT 0,
        `last_coords` VARCHAR(128) NULL DEFAULT NULL,
        `reason` VARCHAR(255) NULL DEFAULT NULL,
        `is_online` TINYINT(1) NOT NULL DEFAULT 0,
        `last_vehicle` VARCHAR(255) NULL DEFAULT NULL,
        `last_seen_at` TIMESTAMP NULL DEFAULT NULL,
        `updated_at` TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
        PRIMARY KEY (`char_id`),
        KEY `idx_character_heat_stars` (`stars`, `updated_at`)
    ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4
]]

-- Heat saved by earlier versions of this bridge, copied across once. Rows already in character_heat win.
local COPY_OLD_TABLE = [[
    INSERT IGNORE INTO `character_heat` (`char_id`, `heat_score`, `stars`, `last_coords`, `is_online`)
    SELECT `charid`, `heat_score`, `stars`,
        IF(`last_x` IS NULL OR (`last_x` = 0 AND `last_y` = 0), NULL,
            CONCAT('{"x":', ROUND(`last_x`, 1), ',"y":', ROUND(`last_y`, 1), ',"z":', ROUND(COALESCE(`last_z`, 0), 1), '}')),
        0
    FROM `vmenu_wanted`
]]

local function ensureTable()
    if tableReady or not hasDatabase() then return tableReady end

    exports.oxmysql:query_async(CREATE_TABLE)
    -- Tables made by the first version of this bridge lack the sighting columns.
    exports.oxmysql:query_async('ALTER TABLE `character_heat` ADD COLUMN IF NOT EXISTS `last_vehicle` VARCHAR(255) NULL DEFAULT NULL AFTER `is_online`')
    exports.oxmysql:query_async('ALTER TABLE `character_heat` ADD COLUMN IF NOT EXISTS `last_seen_at` TIMESTAMP NULL DEFAULT NULL AFTER `last_vehicle`')

    local old = exports.oxmysql:scalar_async([[
        SELECT COUNT(*) FROM information_schema.TABLES
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'vmenu_wanted'
    ]])
    if tonumber(old) and tonumber(old) > 0 then
        exports.oxmysql:query_async(COPY_OLD_TABLE)
    end

    -- Nobody is in the server while it starts, so nobody is online. Characters already loaded
    -- (a vMenu restart) are marked online again by their next save.
    exports.oxmysql:query_async('UPDATE `character_heat` SET `is_online` = 0 WHERE `is_online` = 1')

    local database = exports.oxmysql:scalar_async('SELECT DATABASE()')
    print(('[vMenu wanted] Saving wanted heat to %s.character_heat. The department panel must read the same database.')
        :format(tostring(database)))

    tableReady = true
    return true
end

-- RP names, so the panel can show them without joining nd_characters. Filled as characters load.
local names = {}

local function nameOf(character)
    local first, last = character.firstname, character.lastname
    if type(first) ~= 'string' and type(last) ~= 'string' then
        return type(character.fullname) == 'string' and character.fullname or nil
    end
    local name = (('%s %s'):format(first or '', last or '')):gsub('^%s+', ''):gsub('%s+$', '')
    return name ~= '' and name:sub(1, 101) or nil
end

local function round1(value)
    value = tonumber(value)
    if not value or value ~= value or value == math.huge or value == -math.huge then return nil end
    return math.floor(value * 10 + 0.5) / 10
end

local function coordsJson(x, y, z)
    x, y, z = round1(x), round1(y), round1(z) or 0.0
    if not x or not y or (x == 0 and y == 0) then return nil end
    return json.encode({ x = x, y = y, z = z })
end

-- GTA V vehicle colour indices (GET_VEHICLE_COLOURS) to names, for the panel and CAD.
local COLOURS = {
    [0] = 'Black', 'Graphite Black', 'Black Steel', 'Dark Silver', 'Silver', 'Blue Silver', 'Steel Grey',
    'Shadow Silver', 'Stone Silver', 'Midnight Silver', 'Gun Metal', 'Anthracite Grey', 'Matte Black',
    'Matte Grey', 'Matte Light Grey', 'Util Black', 'Util Black Poly', 'Util Dark Silver', 'Util Silver',
    'Util Gun Metal', 'Util Shadow Silver', 'Worn Black', 'Worn Graphite', 'Worn Silver Grey', 'Worn Silver',
    'Worn Blue Silver', 'Worn Shadow Silver', 'Red', 'Torino Red', 'Formula Red', 'Blaze Red', 'Graceful Red',
    'Garnet Red', 'Desert Red', 'Cabernet Red', 'Candy Red', 'Sunrise Orange', 'Classic Gold', 'Orange',
    'Matte Red', 'Matte Dark Red', 'Matte Orange', 'Matte Yellow', 'Util Red', 'Util Bright Red',
    'Util Garnet Red', 'Worn Red', 'Worn Golden Red', 'Worn Dark Red', 'Dark Green', 'Racing Green',
    'Sea Green', 'Olive Green', 'Green', 'Gasoline Blue Green', 'Matte Lime Green', 'Util Dark Green',
    'Util Green', 'Worn Dark Green', 'Worn Green', 'Worn Sea Wash', 'Midnight Blue', 'Dark Blue', 'Saxony Blue',
    'Blue', 'Mariner Blue', 'Harbor Blue', 'Diamond Blue', 'Surf Blue', 'Nautical Blue', 'Bright Blue',
    'Purple Blue', 'Spinnaker Blue', 'Ultra Blue', 'Bright Blue', 'Util Dark Blue', 'Util Midnight Blue',
    'Util Blue', 'Util Sea Foam Blue', 'Util Lightning Blue', 'Util Maui Blue', 'Util Bright Blue',
    'Matte Dark Blue', 'Matte Blue', 'Matte Midnight Blue', 'Worn Dark Blue', 'Worn Blue', 'Worn Light Blue',
    'Taxi Yellow', 'Race Yellow', 'Bronze', 'Yellow Bird', 'Lime', 'Champagne', 'Pueblo Beige', 'Dark Ivory',
    'Choco Brown', 'Golden Brown', 'Light Brown', 'Straw Beige', 'Moss Brown', 'Biston Brown', 'Beechwood',
    'Dark Beechwood', 'Choco Orange', 'Beach Sand', 'Sun Bleached Sand', 'Cream', 'Util Brown',
    'Util Medium Brown', 'Util Light Brown', 'White', 'Frost White', 'Worn Honey Beige', 'Worn Brown',
    'Worn Dark Brown', 'Worn Straw Beige', 'Brushed Steel', 'Brushed Black Steel', 'Brushed Aluminium',
    'Chrome', 'Worn Off White', 'Util Off White', 'Worn Orange', 'Worn Light Orange', 'Securicor Green',
    'Worn Taxi Yellow', 'Police Blue', 'Matte Green', 'Matte Brown', 'Worn Orange', 'Matte White', 'Worn White',
    'Worn Olive Army Green', 'Pure White', 'Hot Pink', 'Salmon Pink', 'Vermillion Pink', 'Orange', 'Green',
    'Blue', 'Black Blue', 'Black Purple', 'Black Red', 'Hunter Green', 'Purple', 'Very Dark Blue',
    'Modshop Black', 'Matte Purple', 'Matte Dark Purple', 'Lava Red', 'Matte Forest Green', 'Matte Olive Drab',
    'Matte Desert Brown', 'Matte Desert Tan', 'Matte Foliage Green', 'Alloy', 'Epsilon Blue', 'Pure Gold',
    'Brushed Gold',
}

local function colourName(index)
    index = tonumber(index)
    return index and COLOURS[math.floor(index)] or nil
end

-- {"model","label","plate","color","primary","secondary"}, or nil when the suspect was on foot.
local function vehicleJson(model, label, plate, primary, secondary)
    if type(label) ~= 'string' or label == '' then return nil end
    local p, s = colourName(primary), colourName(secondary)
    local colour = p and s and p ~= s and (p .. ' / ' .. s) or p or s
    local out = {
        model = type(model) == 'string' and model ~= '' and model:lower():sub(1, 32) or nil,
        label = label:sub(1, 48),
        plate = type(plate) == 'string' and plate ~= '' and plate:sub(1, 12) or nil,
        color = colour,
        primary = tonumber(primary),
        secondary = tonumber(secondary),
    }
    local text = json.encode(out)
    return #text <= 255 and text or json.encode({ label = out.label, plate = out.plate })
end

local function characterLoaded(src, charid, name)
    src, charid = tonumber(src), tonumber(charid)
    -- Not gated on enabled(): the C# side needs to know the charid even while the system is off, or turning
    -- it on later would leave everyone keyed by connection and nothing would reach character_heat.
    if not src or not charid then return end

    if name then names[charid] = name end

    CreateThread(function()
        local heat, x, y, z, reason, saved = 0.0, 0.0, 0.0, 0.0, '', false

        if ensureTable() then
            local row = exports.oxmysql:single_async(
                'SELECT heat_score, last_coords, reason FROM character_heat WHERE char_id = ?', { charid })

            if row then
                saved = true
                heat = tonumber(row.heat_score) or 0.0
                reason = type(row.reason) == 'string' and row.reason or ''

                local ok, coords = pcall(json.decode, row.last_coords or '')
                if ok and type(coords) == 'table' then
                    x, y, z = tonumber(coords.x) or 0.0, tonumber(coords.y) or 0.0, tonumber(coords.z) or 0.0
                end
            end
        end

        TriggerEvent(LOADED, src, charid, saved, heat + 0.0, x + 0.0, y + 0.0, z + 0.0, reason)
    end)
end

AddEventHandler('ND:characterLoaded', function(character)
    if type(character) == 'table' then
        characterLoaded(character.source, character.id, nameOf(character))
    end
end)

AddEventHandler('ND:characterUnloaded', function(src, character)
    if type(character) == 'table' and tonumber(character.id) then
        TriggerEvent(UNLOADED, tonumber(src) or 0, tonumber(character.id))
    end
end)

-- Only the C# server raises this. Clients cannot raise a local server event.
AddEventHandler(SAVE, function(charid, heat, stars, x, y, z, reason, online, vModel, vLabel, plate, primary, secondary, spotted)
    if GetInvokingResource() ~= nil and GetInvokingResource() ~= GetCurrentResourceName() then return end
    charid = tonumber(charid)
    if not charid then return end
    if not ensureTable() then
        if not warnedNoDatabase then
            warnedNoDatabase = true
            print('^3[vMenu wanted] oxmysql is not started, so wanted heat is not saved and the department panel sees nothing.^7')
        end
        return
    end

    stars = math.max(0, math.min(5, math.floor(tonumber(stars) or 0)))
    reason = type(reason) == 'string' and reason ~= '' and reason:sub(1, 255) or nil

    spotted = spotted == true or spotted == 1
    local coords = coordsJson(x, y, z)

    -- A save without a position keeps the last one the table has. last_seen_at and last_vehicle only move when a
    -- real player actually saw the suspect since the last save. last_seen_at and last_vehicle are assigned before
    -- last_coords, because MariaDB evaluates the list left to right.
    exports.oxmysql:update([[
        INSERT INTO character_heat
            (char_id, character_name, heat_score, stars, last_coords, reason, is_online, last_vehicle, last_seen_at)
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, IF(?, CURRENT_TIMESTAMP, NULL))
        ON DUPLICATE KEY UPDATE
            last_seen_at = IF(?, CURRENT_TIMESTAMP, last_seen_at),
            last_vehicle = IF(?, VALUES(last_vehicle), last_vehicle),
            character_name = COALESCE(VALUES(character_name), character_name),
            heat_score = VALUES(heat_score),
            stars = VALUES(stars),
            last_coords = COALESCE(VALUES(last_coords), last_coords),
            reason = VALUES(reason),
            is_online = VALUES(is_online),
            updated_at = CURRENT_TIMESTAMP
    ]], {
        charid,
        names[charid],
        tonumber(heat) or 0,
        stars,
        coords,
        reason,
        (online == true or online == 1) and 1 or 0,
        spotted and vehicleJson(vModel, vLabel, plate, primary, secondary) or nil,
        spotted and coords ~= nil,
        spotted and coords ~= nil,
        spotted,
    }, function(affected)
        if not loggedFirstSave and stars > 0 then
            loggedFirstSave = true
            print(('[vMenu wanted] Saved character %d at %d star(s) to character_heat (%s).')
                :format(charid, stars, tostring(affected)))
        end
    end)
end)

-- A player called 911 about an assault through the in-game prompt. Only the C# server raises this. The call goes
-- into the web CAD's calls list (mamba-web cad_calls) when that table exists; without the CAD nothing is written.
local CAD_CALL = 'vMenu.Enhanced:Wanted:CadCall'
local cadTable = nil

local function hasCadTable()
    if cadTable ~= nil then return cadTable end
    local row = exports.oxmysql:single_async(
        "SELECT COUNT(*) AS n FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'cad_calls'")
    cadTable = row ~= nil and tonumber(row.n) == 1
    if not cadTable then
        print('^3[vMenu wanted] cad_calls does not exist, so 911 calls are not sent to the web CAD (run cad/sql/004_cad.sql).^7')
    end
    return cadTable
end

local function postalAt(x, y, z)
    if GetResourceState('nearest-postal') ~= 'started' then return nil end
    local ok, postal = pcall(function()
        return exports['nearest-postal']:getPostalServer(vector3(x, y, z))
    end)
    if ok and type(postal) == 'table' and postal.code then return tostring(postal.code):sub(1, 16) end
    return nil
end

local function vehicleText(raw)
    local ok, vehicle = pcall(json.decode, raw or '')
    if not ok or type(vehicle) ~= 'table' then return nil end
    local parts = {}
    if vehicle.color and vehicle.color ~= '' then parts[#parts + 1] = vehicle.color end
    parts[#parts + 1] = vehicle.label or vehicle.model or 'vehicle'
    local text = table.concat(parts, ' ')
    if vehicle.plate and vehicle.plate ~= '' then text = text .. ' (plate ' .. vehicle.plate .. ')' end
    return text
end

AddEventHandler(CAD_CALL, function(charid, playerName, crime, x, y, z, callerCharId, callerName, callerIsVictim, street, stars)
    if GetInvokingResource() ~= nil and GetInvokingResource() ~= GetCurrentResourceName() then return end
    if not hasDatabase() then return end

    CreateThread(function()
        if not hasCadTable() then return end

        charid, callerCharId = tonumber(charid) or 0, tonumber(callerCharId) or 0
        x, y, z = tonumber(x) or 0.0, tonumber(y) or 0.0, tonumber(z) or 0.0
        local suspect = names[charid] or (playerName ~= '' and playerName) or 'Unknown person'
        local caller = names[callerCharId] or (callerName ~= '' and callerName) or 'Anonymous'
        local place = type(street) == 'string' and street ~= '' and street or nil
        local postal = postalAt(x, y, z)
        crime = type(crime) == 'string' and crime ~= '' and (crime:sub(1, 1):upper() .. crime:sub(2)) or 'Assault'

        local vehicle
        if charid > 0 then
            local row = exports.oxmysql:single_async('SELECT last_vehicle FROM character_heat WHERE char_id = ?', { charid })
            vehicle = row and vehicleText(row.last_vehicle)
        end

        local lines = {
            ('%s reported by %s (%s).'):format(crime, caller, callerIsVictim and 'victim' or 'witness'),
            ('Suspect: %s%s.'):format(suspect, charid > 0 and (' (character #' .. charid .. ')') or ''),
            ('Wanted level: %d star(s).'):format(tonumber(stars) or 0),
        }
        if vehicle then lines[#lines + 1] = ('Last seen vehicle: %s.'):format(vehicle) end
        lines[#lines + 1] = ('Coordinates: %.1f, %.1f.'):format(x, y)

        local id = exports.oxmysql:insert_async([[
            INSERT INTO cad_calls (code, title, location, postal, priority, status, description, units, department, created_by)
            VALUES (?, ?, ?, ?, 2, 'pending', ?, '[]', NULL, 'vMenu 911')
        ]], {
            '10-10',
            (('%s reported: %s'):format(crime, suspect)):sub(1, 160),
            place and place:sub(1, 160) or nil,
            postal,
            table.concat(lines, '\n'),
        })

        if id then
            exports.oxmysql:insert_async('INSERT INTO cad_call_log (call_id, author, text) VALUES (?, ?, ?)',
                { id, 'vMenu 911', ('911 call from %s'):format(caller):sub(1, 1000) })
            print(('[vMenu wanted] 911 call %d sent to the CAD: %s reported %s.'):format(id, caller, suspect))
        end
    end)
end)

-- After a vMenu restart, pick up every character that is already loaded.
CreateThread(function()
    Wait(2000)
    print(('[vMenu wanted] vMenu.Enhanced.Wanted.Enabled is %s, oxmysql is %s, ND_Core is %s.')
        :format(enabled() and 'on' or 'OFF', GetResourceState('oxmysql'), GetResourceState('ND_Core')))
    if not enabled() then
        print('^3[vMenu wanted] The wanted system is off: GTA NPC police stay on and nothing is saved for the panel. '
            .. 'Add  setr vMenu.Enhanced.Wanted.Enabled true  to server.cfg.^7')
    end
    if GetResourceState('ND_Core') ~= 'started' then return end

    local ok, players = pcall(function() return exports.ND_Core:getPlayers() end)
    if not ok or type(players) ~= 'table' then return end

    for _, character in pairs(players) do
        if type(character) == 'table' then
            characterLoaded(character.source, character.id, nameOf(character))
        end
    end
end)
