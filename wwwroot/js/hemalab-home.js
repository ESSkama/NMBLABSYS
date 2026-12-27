(function () {
    "use strict";
    const toggle = document.querySelector(".menu-toggle");
    const nav = document.getElementById("main-navigation");
    if (!toggle || !nav) return;
    document.documentElement.classList.add("js-enabled");
    toggle.hidden = false;
    function closeMenu() {
        nav.classList.remove("is-open");
        toggle.setAttribute("aria-expanded", "false");
    }
    toggle.addEventListener("click", function () {
        const open = nav.classList.toggle("is-open");
        toggle.setAttribute("aria-expanded", String(open));
    });
    nav.addEventListener("click", function (event) {
        if (event.target.closest("a")) closeMenu();
    });
    document.addEventListener("keydown", function (event) {
        if (event.key === "Escape" && nav.classList.contains("is-open")) {
            closeMenu();
            toggle.focus();
        }
    });
    window.matchMedia("(min-width: 801px)").addEventListener("change", closeMenu);
})();
