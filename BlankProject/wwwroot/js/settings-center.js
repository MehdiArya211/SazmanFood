/* Settings navigation is presentation only: form fields stay in their original forms. */
(function () {
    'use strict';
    var root = document.querySelector('.quota-policy-page');
    if (!root) return;

    var panels = Array.from(root.querySelectorAll('[data-settings-panel]'));
    var links = Array.from(root.querySelectorAll('[data-settings-link]'));
    var mobileToggle = root.querySelector('.settings-mobile-toggle');
    var mobileMenu = root.querySelector('#settings-nav-list');
    var mobile = window.matchMedia('(max-width: 767px)');
    var activePanel;
    var menuOpen = false;

    function syncMenu() {
        var visible = !mobile.matches || menuOpen;
        mobileToggle.hidden = !mobile.matches;
        mobileToggle.setAttribute('aria-expanded', String(visible));
        mobileMenu.hidden = !visible;
        var current = links.find(function (link) {
            return activePanel && link.getAttribute('href') === '#' + activePanel.id;
        });
        mobileToggle.querySelector('span').textContent = current
            ? current.querySelector('span').textContent : 'بخش‌های تنظیمات';
    }

    function getPanel() {
        var id = window.location.hash.slice(1);
        try { id = decodeURIComponent(id); } catch (_) { id = ''; }
        if (!id || id === 'quota-policy-settings') id = 'food-timing-settings';
        return panels.find(function (panel) { return panel.id === id; })
            || panels.find(function (panel) { return panel.id === 'food-timing-settings'; })
            || panels[0];
    }

    function showPanel(scroll, focus) {
        activePanel = getPanel();
        if (!activePanel) return;
        panels.forEach(function (panel) { panel.hidden = panel !== activePanel; });
        links.forEach(function (link) {
            var selected = link.getAttribute('href') === '#' + activePanel.id;
            link.classList.toggle('is-current', selected);
            if (selected) link.setAttribute('aria-current', 'location');
            else link.removeAttribute('aria-current');
        });
        menuOpen = false;
        syncMenu();
        if (focus) activePanel.focus({ preventScroll: true });
        if (scroll) activePanel.scrollIntoView({ block: 'start' });
    }

    mobileToggle.addEventListener('click', function () {
        menuOpen = !menuOpen;
        syncMenu();
    });
    function onViewportChange() { menuOpen = false; syncMenu(); }
    if (mobile.addEventListener) mobile.addEventListener('change', onViewportChange);
    else mobile.addListener(onViewportChange);

    links.forEach(function (link) {
        link.addEventListener('click', function (event) {
            if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button > 0) return;
            event.preventDefault();
            var hash = link.getAttribute('href');
            if (window.location.hash !== hash) window.history.pushState(null, '', hash);
            showPanel(true, true);
        });
    });
    window.addEventListener('hashchange', function () { showPanel(true, false); });
    window.addEventListener('popstate', function () {
        if (getPanel() !== activePanel) showPanel(true, false);
    });
    showPanel(false, false);
    if (window.location.hash) window.requestAnimationFrame(function () {
        if (activePanel) activePanel.scrollIntoView({ block: 'start' });
    });

    var form = root.querySelector('#food-timing-form');
    if (!form) return;
    var tabBar = form.querySelector('.timing-tabs');
    var tabs = Array.from(form.querySelectorAll('[data-timing-tab]'));
    var sections = Array.from(form.querySelectorAll('[data-timing-group]'));

    function showTimingGroup(group) {
        tabs.forEach(function (tab) {
            tab.setAttribute('aria-pressed', String(tab.dataset.timingTab === group));
        });
        sections.forEach(function (section) {
            // Do not disable or remove controls: all groups must be saved together.
            section.hidden = section.dataset.timingGroup !== group;
        });
    }

    tabs.forEach(function (tab) {
        tab.addEventListener('click', function () { showTimingGroup(tab.dataset.timingTab); });
    });
    tabBar.hidden = false;
    showTimingGroup('reservation');

    // Native constraint validation must reveal the first problem, even in a hidden
    // group or inside the per-day details element. Keep the rest of the form intact.
    var validationInProgress = false;
    form.addEventListener('invalid', function (event) {
        if (validationInProgress) return;
        validationInProgress = true;
        window.setTimeout(function () { validationInProgress = false; }, 0);
        var section = event.target.closest('[data-timing-group]');
        if (section) showTimingGroup(section.dataset.timingGroup);
        var details = event.target.closest('details');
        if (details) details.open = true;
    }, true);
})();
