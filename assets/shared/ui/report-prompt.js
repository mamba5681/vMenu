"use strict";

/*
   The 911 prompt after an assault (see report-prompt.css). The game sends report_prompt with the text, the
   keys the player has bound and how long it stays up, and report_prompt_close when somebody called, the
   player pressed a key, or it ran out. Nothing here takes input: the keys are FiveM key mappings.
*/
(() => {
    const EXIT_MS = 170;
    const MAX_SHOWN = 3;

    const root = document.createElement("div");
    root.id = "report-prompts";
    document.body.appendChild(root);

    const shown = new Map();

    function el(tag, className, text) {
        const node = document.createElement(tag);
        if (className) {
            node.className = className;
        }
        if (text !== undefined) {
            node.textContent = String(text);
        }
        return node;
    }

    function key(className, keyText, label) {
        const wrap = el("span", "key " + className);
        wrap.appendChild(el("kbd", null, keyText));
        wrap.appendChild(el("span", null, label));
        return wrap;
    }

    function remove(id) {
        const entry = shown.get(id);
        if (!entry) {
            return;
        }
        shown.delete(id);
        clearTimeout(entry.timer);
        entry.node.classList.add("leaving");
        setTimeout(() => entry.node.remove(), EXIT_MS);
    }

    function show(data) {
        const id = Number(data.id);
        if (!Number.isFinite(id)) {
            return;
        }
        remove(id);

        const seconds = Math.max(1, Number(data.seconds) || 20);
        const node = el("div", "report-prompt");

        const heading = el("div", "heading");
        heading.appendChild(el("span", "dot"));
        heading.appendChild(el("span", null, data.title || "ASSAULT"));
        node.appendChild(heading);

        node.appendChild(el("div", "text", data.text || ""));

        const keys = el("div", "keys");
        keys.appendChild(key("call", data.callKey || "Y", data.callLabel || "Call 911"));
        keys.appendChild(key("ignore", data.ignoreKey || "BACKSPACE", data.ignoreLabel || "Ignore"));
        node.appendChild(keys);

        const progress = el("div", "progress");
        node.appendChild(progress);
        progress.animate([{ transform: "scaleX(1)" }, { transform: "scaleX(0)" }], {
            duration: seconds * 1000,
            easing: "linear",
            fill: "forwards",
        });

        root.appendChild(node);
        shown.set(id, { node, timer: setTimeout(() => remove(id), seconds * 1000) });

        while (shown.size > MAX_SHOWN) {
            remove(shown.keys().next().value);
        }
    }

    window.addEventListener("message", event => {
        let data = event.data;

        if (typeof data === "string") {
            try {
                data = JSON.parse(data);
            } catch {
                return;
            }
        }

        if (!data || typeof data !== "object") {
            return;
        }

        if (data.type === "report_prompt") {
            show(data);
        } else if (data.type === "report_prompt_close") {
            remove(Number(data.id));
        }
    });
})();
