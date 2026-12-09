// MudBlazor 9 wraps custom ActivatorContent in an unnamed role="button" div.
// Give that wrapper the name of its labelled inner control so the icon-only
// notification bell and account menu are announced by screen readers.
window.fmcLabelMenuActivators = function () {
    document.querySelectorAll('.mud-menu .mud-menu-activator[role="button"]').forEach(function (el) {
        if (el.hasAttribute('aria-label')) return;
        var labelled = el.querySelector('[aria-label]');
        el.setAttribute('aria-label', labelled ? labelled.getAttribute('aria-label') : 'Open menu');
    });
};

// Move a fixed overlay out of an animated dialog (whose transform would otherwise
// become the containing block) so it truly covers the viewport.
window.fmcMoveToBody = function (el) {
    if (el && el.parentElement !== document.body) document.body.appendChild(el);
};
