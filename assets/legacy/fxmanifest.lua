-- Manifest data
fx_version 'cerulean'
games { 'gta5' }

-- Resource stuff
name 'vMenu Enhanced'
description 'vMenu Enhanced for regular FiveM (GTA V Legacy). Server sided trainer/menu with custom permissions.'
version 'versiongoeshere'
author 'Tom Grobbe'
url 'https://github.com/TomGrobbe/vMenu/'

ui_page 'ui/index.html'

files {
    'ui/**/*',

    -- A wildcard, so a language an owner adds is picked up without touching this file.
    'language/*.json',

    'config/tattoos.json',

    'client/*.dll',
}

-- Client assembly
client_script 'client/vMenu.Legacy.Core.net.dll'
client_script 'client/struct_natives.lua'

-- Nearest postal for the location display, from the nearest-postal resource when it runs.
client_script 'client/postal.lua'

-- exports['<this resource>']:Notify(message, style, duration) for other resources.
client_script 'client/notify.lua'

node_version '22'

-- The wanted system's ND_Core and oxmysql bridge is Lua.
lua54 'yes'

-- Server assembly.
server_scripts {
    'server/net_bridge.js',
    'server/wanted_aop.lua',
    'server/wanted_bridge.lua',
    'server/death_bridge.lua',
    'server/vMenu.Legacy.Core.Server.net.dll',
}
