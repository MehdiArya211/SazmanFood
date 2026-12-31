const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const read = file => fs.readFileSync(path.join(__dirname, '..', file), 'utf8');
const view = read('BlankProject/Areas/FoodPlan/Views/FoodPlan/AddFoodPlanDay.cshtml');
const controller = read('BlankProject/Areas/FoodPlan/Controllers/FoodPlanController.cs');
const manager = read('BLL/FoodPlanBL/FoodPlanDay/FoodPlanDayManager.cs');
const source = read('BlankProject/wwwroot/Areas/FoodPlan/FoodPlan.js');
const postForm = view.match(/<form\b[^>]*class="food-plan-day-form"[^>]*>([\s\S]*?)<\/form>/)[1];
const names = [...postForm.matchAll(/<(?:input|select)\b[^>]*asp-for="([^"]+)"/g)].map(x => x[1]);

test('both identifiers are in the submitted meal form, never the quick-create form', () => {
    for (const name of ['FoodPlanId','FoodPlanDayId','DayId','MealId','FoodId','FoodDesserId','FoodDorchinId','Count']) {
        assert(names.includes(name), name);
    }
    for (const name of ['FoodPlanId','FoodPlanDayId']) {
        assert.equal((view.match(new RegExp('asp-for="' + name + '"', 'g')) || []).length, 1);
        assert.match(postForm, new RegExp('<input asp-for="' + name + '"[^>]*type="hidden"'));
    }
    assert.match(postForm, /@Html\.AntiForgeryToken\(\)/);
    assert.match(view, /editing = Model\.FoodPlanDayId > 0/);
    assert.match(view, /ذخیره ویرایش/);
});

function harness(values, response = {status:true, message:'saved'}) {
    const requests = [], reloads = [], errors = [], notifications = [];
    let disabled = false;
    const form = { validate(){}, valid(){return true;},
        find(sel) {
            const name = /^\[name=([^\]]+)\]$/.exec(sel);
            if (name) return {val:() => names.includes(name[1]) ? values[name[1]] : undefined};
            if (sel === '.error') return { text: msg => errors.push(msg) };
            if (sel === '#meal-entry-submit') return {prop: (key, value) => {disabled = value;}};
            throw new Error('Unexpected selector: '+sel);
        },
        attr:() => '/FoodPlan/FoodPlan/CreateAddFood',
        serialize:() => new URLSearchParams(names.filter(n => values[n] !== undefined).map(n => [n,values[n]])).toString()
    };
    const $ = obj => { assert.equal(obj, form); return form; };
    $.post = (url,data,callback) => { requests.push({url,data:new URLSearchParams(data)}); callback(response); return {fail(){}}; };
    const ctx = {window:{location:{href:'http://localhost/FoodPlan/FoodPlan/Index'}}, controller:'profile', action:'edit', $, showNotification:(...v)=>notifications.push(v)};
    vm.runInNewContext(source,ctx);
    ctx.foodPlan.foodPlanDay.loadForm = (...args) => reloads.push(args);
    const submit = () => ctx.foodPlan.foodPlanDay.save({currentTarget:form,preventDefault(){}});
    return {submit, requests,reloads,errors,notifications,disabled:()=>disabled};
}

test('actual client save transmits correct plan and row IDs on add and edit', () => {
    for (const row of ['0','248']) {
        const h = harness({FoodPlanId:'71',FoodPlanDayId:row,DayId:'2',MealId:'3',FoodId:'89',FoodDesserId:'',FoodDorchinId:'',Count:''});
        h.submit();
        assert.equal(h.requests.length,1);
        assert.equal(h.requests[0].data.get('FoodPlanId'),'71');
        assert.equal(h.requests[0].data.get('FoodPlanDayId'),row);
        assert.equal(h.requests[0].data.get('FoodId'),'89');
        assert.deepEqual(h.reloads,[['71','2','3']]);
        assert.equal(h.disabled(),false);
    }
});

test('missing, zero plan or missing edit row cannot silently create a new record', () => {
    for (const values of [{FoodPlanId:'0',FoodPlanDayId:'0'},{FoodPlanId:'71'},{FoodPlanDayId:'248'},{FoodPlanId:'71',FoodPlanDayId:'-5'}]) {
        const h = harness(values);
        h.submit();
        assert.equal(h.requests.length,0);
        assert.equal(h.errors.length,1);
    }
    const h = harness({FoodPlanId:'71',FoodPlanDayId:'248',DayId:'2',MealId:'3',FoodId:'89'},{status:false,message:'invalid'});
    h.submit();
    assert.deepEqual(h.errors,['invalid']);
    assert.equal(h.reloads.length,0);
    assert.equal(h.disabled(),false);
});

test('server rejects missing IDs and edits only an existing row in the selected non-deleted plan', () => {
    assert.match(controller,/Request\.Form\.ContainsKey\(nameof\(FoodPlanDayDataTableDTO\.FoodPlanId\)\)/);
    assert.match(controller,/Request\.Form\.ContainsKey\(nameof\(FoodPlanDayDataTableDTO\.FoodPlanDayId\)\)/);
    assert.match(controller,/model\.FoodPlanId != foodPlanId/);
    assert.doesNotMatch(controller,/model\.FoodPlanId = foodPlanId;/);
    assert.match(controller,/if \(model\.FoodPlanDayId == 0\)/);
    assert.match(manager,/x\.Id == model\.FoodPlanDayId && x\.FoodPlanId == model\.FoodPlanId && x\.IsDeleted != true/);
    assert.match(manager,/if \(FPDEdit == null\)/);
    assert.doesNotMatch(manager,/FPDEdit\.FoodPlanId\s*=/);
    assert.match(manager,/UOW\.FoodPlan\.Any\(x => x\.Id == model\.FoodPlanId && x\.IsDeleted != true\)/);
    assert.match(manager,/UOW\.Days\.Any\(x => x\.Id == model\.DayId\)/);
    assert.match(manager,/UOW\.Meal\.Any\(x => x\.Id == model\.MealId\)/);
    assert.match(manager,/x\.Id == model\.FoodId && x\.IsDeleted != true && x\.FoodTypesId == 3/);
    assert.match(manager,/model\.FoodDesserId\.HasValue/);
    assert.match(manager,/model\.FoodDorchinId\.HasValue/);
    assert.match(controller,/\[ValidateAntiForgeryToken\]\s*public IActionResult CreateAddFood/);
});
