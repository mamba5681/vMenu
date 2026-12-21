-- Public notification export, so any resource can use vMenu's notification stack:
--
--   exports['vMenu']:Notify('Vehicle stored.', 'success')            -- style: info | success | warning | error
--   exports['vMenu']:Notify('Vehicle stored.', 'success', 10000)     -- duration in ms (5000 to 30000)
--   exports['vMenu']:Notify({ message = 'Vehicle stored.', style = 'success', duration = 10000 })
--
-- 'vMenu' is whatever this resource's folder is called. The vmenu:notify client event does the same and
-- does not depend on the folder name: TriggerEvent('vmenu:notify', message, durationMs, style), or from
-- the server TriggerClientEvent('vmenu:notify', playerId, message, durationMs, style).

local STYLES <const> = { info = true, success = true, warning = true, error = true }

-- Common names other notification systems use, so existing calls can be pointed here unchanged.
local ALIASES <const> = { inform = 'info', primary = 'info', ok = 'success', warn = 'warning', danger = 'error' }

local function notify(message, style, duration)
    if type(message) == 'table' then
        local opts = message
        message = opts.message or opts.text or opts.description or opts.title
        style = opts.style or opts.type
        duration = opts.duration or opts.durationMs or opts.time
    end

    if message == nil then
        return
    end

    message = tostring(message)

    if message == '' then
        return
    end

    style = type(style) == 'string' and style:lower() or 'info'
    style = ALIASES[style] or style

    if not STYLES[style] then
        style = 'info'
    end

    duration = math.floor(tonumber(duration) or 0)

    TriggerEvent('vmenu:notify', message, duration, style)
end

exports('Notify', notify)
exports('notify', notify)
