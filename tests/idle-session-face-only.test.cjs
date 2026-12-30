const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const read = file => fs.readFileSync(path.join(__dirname, '..', file), 'utf8');
const service = read('BlankProject/Services/IdleSessions/IdleSessionService.cs');
const middleware = read('BlankProject/Services/IdleSessions/IdleSessionMiddleware.cs');
const controller = read('BlankProject/Areas/Admin/Controllers/IdleSessionController.cs');
const layout = read('BlankProject/Areas/Admin/Views/Shared/_Layout.cshtml');
const auth = read('BlankProject/Controllers/AuthenticationController.cs');

test('only server-authenticated face sessions are subject to inactivity policy', () => {
    const policy = service.slice(service.indexOf('public static bool AppliesTo'), service.indexOf('public async Task<IdleSessionPolicy> Policy'));
    assert.match(policy, /GetUser\(\)\?\.IsEnabled != true/);
    assert.match(policy, /GetInt32\("ImpersonationAdminId"\)\.HasValue/);
    assert.match(policy, /method == "Face" \|\|\s*\(string\.IsNullOrEmpty\(method\) && http\.Session\.GetString\("VerifiedFaceLogin"\) == "true"\)/);
    assert.doesNotMatch(policy, /Request\.|Cookies\[|Query\[/);
    assert.match(middleware, /if \(IdleSessionService\.AppliesTo\(http\) &&/);
    assert(middleware.indexOf('IdleSessionService.AppliesTo(http)') < middleware.indexOf('service.Policy('));
    assert.match(middleware, /policy\.Enabled && DateTimeOffset\.UtcNow\.ToUnixTimeMilliseconds\(\) - last >= policy\.Seconds \* 1000L/);
    assert.match(middleware, /await service\.Expire\(http\)/);
});

test('password sessions never start the inactivity browser monitor or activity API timer', () => {
    assert.match(layout, /@if \(Food\.Services\.IdleSessions\.IdleSessionService\.AppliesTo\(Context\)\)\s*\{\s*<div id="idle-session-monitor"/);
    const status = controller.slice(controller.indexOf('Task<IActionResult> Status()'), controller.indexOf('Task<IActionResult> Activity()'));
    const activity = controller.slice(controller.indexOf('Task<IActionResult> Activity()'), controller.indexOf('Task<IActionResult> Save('));
    const disabled = /if \(!IdleSessionService\.AppliesTo\(HttpContext\)\)\s*return Json\(new \{ enabled = false, seconds = 0, remainingMs = 0L \}\);/;
    assert.match(status, disabled);
    assert.match(activity, disabled);
    assert(activity.indexOf('!IdleSessionService.AppliesTo') < activity.indexOf('service.Touch'));
    assert(status.indexOf('!IdleSessionService.AppliesTo') < status.indexOf('service.Policy'));
});

test('every successful new login resets the inactivity timer and existing configuration is preserved', () => {
    for (const method of ['Face', 'Password']) {
        const marker = 'HttpContext.Session.SetString("LoginMethod", "' + method + '");';
        const start = auth.indexOf(marker);
        assert(start >= 0);
        assert.match(auth.slice(start, start + 300), /HttpContext\.Session\.Remove\(Food\.Services\.IdleSessions\.IdleSessionService\.ActivityKey\)/);
    }
    assert.match(service, /IdleSessionPolicy\(bool Enabled = false, int Seconds = 60\)/);
    assert.match(service, /row\.Value = \(enabled \? "1," : "0,"\) \+ seconds\.ToString/);
    assert.match(controller, /await service\.Save\(enabled, seconds, HttpContext\.RequestAborted\)/);
    const view = read('BlankProject/Areas/Admin/Views/QuotaControl/Index.cshtml');
    assert.match(view, /خروج خودکار فقط برای ورود با چهره فعال باشد/);
    assert.match(view, /name="seconds" type="number" min="10" max="86400"/);
});
