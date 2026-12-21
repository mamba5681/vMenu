-- Nearest postal for the location display, read from the nearest-postal resource
-- (DevBlocky/nearest-postal or a fork with the same getPostal export). Its own on-screen text can stay
-- off. When the resource is not running, or its export fails, the location display shows no postal.

local RESOURCE <const> = 'nearest-postal'
local INTERVAL_MS <const> = 1000

local painted = false

local function readPostal()
    if GetResourceState(RESOURCE) ~= 'started' then
        return nil
    end

    local ok, value = pcall(function()
        return exports[RESOURCE]:getPostal()
    end)

    if not ok or value == nil then
        return nil
    end

    -- Forks return the code itself, or the postal entry with a code field.
    if type(value) == 'table' then
        value = value.code
    end

    if type(value) ~= 'string' and type(value) ~= 'number' then
        return nil
    end

    value = tostring(value)

    return value ~= '' and value or nil
end

CreateThread(function()
    while true do
        local postal = readPostal()

        if postal ~= painted then
            painted = postal
            SendNUIMessage({ type = 'postal', code = postal or '' })
        end

        Wait(INTERVAL_MS)
    end
end)
