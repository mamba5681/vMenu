// MenuAPI swaps a sprite's nui-img url for a cached blob: url once it has loaded, so a stylesheet can
// no longer tell a ticked box from an empty one by its data-sprite. Appending the texture name as a
// url fragment keeps it readable (themes/graphite.css draws its switches from it) and changes nothing
// about how the image loads. Has to run after sprite-cache.min.js and before menuapi.min.js.
(() => {
    const resolve = window.MENUAPI_SPRITE_URL;

    if (typeof resolve !== "function") {
        return;
    }

    window.MENUAPI_SPRITE_URL = (dict, name) => {
        const url = resolve(dict, name);

        return dict === "commonmenu" && typeof name === "string" && name.startsWith("shop_box_")
            ? `${url}#${name}`
            : url;
    };
})();
