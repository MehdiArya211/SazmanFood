const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const view = fs.readFileSync('BlankProject/Areas/Admin/Views/QuotaControl/Index.cshtml', 'utf8');
const script = fs.readFileSync('BlankProject/wwwroot/js/settings-center.js', 'utf8');
const ids = [...view.matchAll(/id="([^"]+)" data-settings-panel/g)].map(match => match[1]);
const anchors = [...view.matchAll(/href="#([^"]+)" data-settings-link/g)].map(match => match[1]);
assert.equal(ids.length, 8);
assert.deepEqual([...anchors].sort(), [...ids].sort());
assert.equal(new Set(anchors).size, anchors.length);
assert.equal((view.match(/data-timing-group="/g) || []).length, 10);
assert.match(view, /name="revision"/);
assert.match(view, /new FormData\(timingForm\)/);
assert.match(view, /name="Days\[@i\]\.CutoffTime"/);
assert.match(view, /settings-center\.css" asp-append-version="true"/);
assert.match(view, /settings-center\.js" asp-append-version="true"/);

function element(props = {}) {
    const attributes = new Map(), listeners = new Map();
    return {
        hidden: false, classList: { toggle() {} }, label: {textContent: ''},
        setAttribute(name, value) { attributes.set(name, value); },
        getAttribute(name) { return attributes.get(name); },
        removeAttribute(name) { attributes.delete(name); },
        addEventListener(name, callback) { listeners.set(name, callback); },
        emit(name, event = {}) { listeners.get(name)?.(event); },
        querySelector() { return this.label; },
        focus() {}, scrollIntoView() {}, ...props
    };
}
function harness(hash, small = false) {
    const panels = ids.map(id => element({ id }));
    const links = anchors.map(id => {
        const link = element(); link.setAttribute('href', '#' + id); return link;
    });
    const menu = element(), toggle = element();
    const groups = ['reservation','print','face'];
    const tabs = groups.map(timingTab => element({dataset: {timingTab}}));
    const sections = groups.map(timingGroup => element({dataset: {timingGroup}}));
    const bar = element(), form = element({
        querySelector: () => bar,
        querySelectorAll: selector => selector === '[data-timing-tab]' ? tabs : sections
    });
    const root = {
        querySelectorAll: selector => selector === '[data-settings-panel]' ? panels : links,
        querySelector: selector => ({'.settings-mobile-toggle': toggle,'#settings-nav-list': menu, '#food-timing-form': form})[selector]
    };
    const location = {hash}, viewport = element({matches: small}), timers = [];
    const window = element({
        location, matchMedia: () => viewport,
        history: {pushState(_state, _title, url) { location.hash = url; }},
        requestAnimationFrame(fn) { fn(); },
        setTimeout(fn) { timers.push(fn); }
    });
    vm.runInNewContext(script, {document: {querySelector: () => root}, window, Array, String, decodeURIComponent});
    return {panels, links, location, window, viewport, menu, toggle, tabs, sections, form, timers,
        active: () => panels.filter(panel => !panel.hidden).map(panel => panel.id),
        click: id => links[anchors.indexOf(id)].emit('click', {button:0, preventDefault() {}})
    };
}
let h = harness('#general-system-settings');
assert.deepEqual(h.active(), ['general-system-settings']);
assert.equal(h.links[anchors.indexOf('general-system-settings')].getAttribute('aria-current'),'location');
h.click('face-no-reservation-message-settings');
assert.equal(h.location.hash, '#face-no-reservation-message-settings');
assert.deepEqual(h.active(), ['face-no-reservation-message-settings']);
h.location.hash = '#quota-policy-settings';
h.window.emit('hashchange');
assert.deepEqual(h.active(), ['food-timing-settings']);
assert.deepEqual(harness('#%broken').active(), ['food-timing-settings']);
h = harness('', true);
assert.equal(h.menu.hidden, true);
h.toggle.emit('click');
assert.equal(h.menu.hidden, false);
h.click('support-chat-settings');
assert.equal(h.menu.hidden, true);
assert.deepEqual(h.active(), ['support-chat-settings']);
h.viewport.matches = false; h.viewport.emit('change');
assert.equal(h.menu.hidden, false);
h.tabs[2].emit('click');
assert.deepEqual(h.sections.map(section => section.hidden), [true,true,false]);
const details = {open:false};
h.form.emit('invalid', {target:{closest: selector => selector === 'details' ? details : h.sections[1]}});
assert.deepEqual(h.sections.map(section => section.hidden), [true,false,true]);
assert.equal(details.open, true);
assert.equal(h.tabs[1].getAttribute('aria-pressed'),'true');
// Subsequent invalid controls cannot switch the first invalid group away.
h.form.emit('invalid', {target:{closest: () => h.sections[0]}});
assert.deepEqual(h.sections.map(section => section.hidden), [true,false,true]);
console.log('Settings center navigation and validation checks passed.');
