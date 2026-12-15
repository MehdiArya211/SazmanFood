(function () {
    'use strict';
    var host = document.getElementById('idle-session-monitor');
    if (!host) return;
    var token = host.querySelector('input[name="__RequestVerificationToken"]').value;
    var enabled = false, deadline = 0, statusBusy = false, activityBusy = false;
    var channel = 'food-session-activity', queuedActivity = false;
    function leave() { window.location.replace(host.dataset.loginUrl); }
    function apply(value) {
        enabled = value.enabled;
        deadline = Date.now() + value.remainingMs;
    }
    async function read(response) {
        if (response.status === 401) { leave(); return null; }
        if (!response.ok) return null;
        return response.json();
    }
    async function status() {
        if (statusBusy) return;
        statusBusy = true;
        try {
            var value = await read(await fetch(host.dataset.statusUrl, {
                credentials: 'same-origin', cache: 'no-store',
                headers: { 'X-Requested-With': 'XMLHttpRequest' }
            }));
            if (value) apply(value);
        } catch (_) {} finally { statusBusy = false; }
    }
    async function activity() {
        if (activityBusy) { queuedActivity = true; return; }
        activityBusy = true;
        try {
            var body = new URLSearchParams(); body.set('__RequestVerificationToken', token);
            var value = await read(await fetch(host.dataset.activityUrl, {
                method: 'POST', credentials: 'same-origin', body: body,
                headers: { 'X-Requested-With': 'XMLHttpRequest' }, keepalive: true
            }));
            if (value) {
                apply(value);
                try { localStorage.setItem(channel, String(Date.now())); } catch (_) {}
            }
        } catch (_) {} finally {
            activityBusy = false;
            if (queuedActivity) { queuedActivity = false; activity(); }
        }
    }
    // Count intentional interaction; pointer movement and automatic requests are not activity.
    ['click', 'keydown', 'touchstart'].forEach(function (name) {
        document.addEventListener(name, function (event) { if (event.isTrusted) activity(); }, { passive: true, capture: true });
    });
    window.addEventListener('storage', function (event) { if (event.key === channel) status(); });
    document.addEventListener('visibilitychange', function () { if (!document.hidden) status(); });
    window.addEventListener('pageshow', status);
    setInterval(function () { if (enabled && Date.now() >= deadline) status(); }, 500);
    setInterval(status, 5000);
    status();
})();
