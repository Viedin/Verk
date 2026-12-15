(() => {
    const active = () => document.querySelector(".library details[open]");
    document.addEventListener("pointerdown", event => {
        const menu = active();
        if (menu && !menu.contains(event.target)) menu.open = false;
    });
    document.addEventListener("keydown", event => {
        const menu = active();
        if (event.key === "Escape" && menu) {
            menu.open = false;
            menu.querySelector("summary").focus();
        }
    });
})();
