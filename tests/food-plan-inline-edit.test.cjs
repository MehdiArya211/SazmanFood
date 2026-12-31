const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const read = p => fs.readFileSync(path.join(__dirname, '..', p), 'utf8');
const source = read('BlankProject/wwwroot/Areas/FoodPlan/FoodPlan.js');
const controller = read('BlankProject/Areas/FoodPlan/Controllers/FoodPlanController.cs');
const manager = read('BLL/FoodPlanBL/FoodPlanDay/FoodPlanDayManager.cs');

function harness({ title = 'new', rowId = '15', planId = '9', confirmed = true, response = {status:true,foodTitle:'new'}, networkError = false } = {}) {
    const requests = [], errors = [], notices = [];
    let saving = false, disabled = false, closed = false, shown = 'old', optionTitle = 'old';
    const attrs = {'data-row-id':rowId, 'data-food-id':'11'};
    const row = {0:{},attr:k=>attrs[k]};
    const form = {0:{},find(){return {val:()=>planId};}};
    const editor = {data(k,v){if(k==='previousTitle')return 'old';if(v===undefined)return saving; saving=v;},closest:()=>row,
        find(s){if(s==='.meal-inline-title')return {val:()=>title};if(s==='.meal-inline-confirm')return {prop:()=>confirmed};
        if(s==='.meal-inline-error')return {text:v=>errors.push(v),empty(){}};
        if(s==='button, input')return {prop(k,v){disabled=v;}};
        throw Error(s);}};
    const $ = s => {
        if(s==='.food-plan-day-form')return form;
        if(s==='#meal-overview-grid .meal-slot-food')return {filter(){return {find(){return {text(v){shown=v;}};}};}};
        if(s==='#FoodId')return {find(){return {filter(){return {text(v){optionTitle=v;}};}};},selectpicker(){}};
        throw Error(s);
    };
    $.contains = () => true;
    $.post = (url,data,success) => {
        requests.push({url,data});
        if(!networkError)success(response);
        return {fail(fn){if(networkError)fn({});return this;},always(fn){fn();return this;}};
    };
    const ctx = {window:{location:{href:'http://localhost/'}},document:{},controller:'profile', action:'edit',$,showNotification:(...v)=>notices.push(v)};
    vm.runInNewContext(source,ctx);
    const target = {id:15, foodId:11, foodTitle:'old',count:7,dessertTitle:'dessert'};
    const sameFood = {id:16, foodId:11, foodTitle:'old'};
    const otherFood = {id:17, foodId:12, foodTitle:'old'};
    ctx.foodPlan.foodPlanDay.overview = [{foods:[target,sameFood,otherFood]}];
    ctx.foodPlan.helpers.getAntiForgeryToken = ()=> 'token';
    ctx.foodPlan.foodPlanDay.closeInlineEditor = ()=> {closed=true;};
    ctx.foodPlan.foodPlanDay.saveInlineEditor(editor);
    return {requests,errors,notices,target,sameFood,otherFood,closed,shown,optionTitle,disabled,saving};
}

test('inline rename sends original food ID, title, confirmation and antiforgery token; never changes IDs', ()=>{
    const h = harness();
    assert.equal(h.requests.length,1);
    assert.equal(h.requests[0].url,'/FoodPlan/FoodPlan/UpdateFoodPlanDayFood');
    assert.deepEqual({...h.requests[0].data},{foodPlanId:'9',foodPlanDayId:'15',foodId:'11',title:'new',previousTitle:'old',confirmSharedTitleChange:true,__RequestVerificationToken:'token'});
    assert.equal(h.target.foodTitle,'new');
    assert.equal(h.target.foodId,11);
    assert.equal(h.target.count,7);
    assert.equal(h.target.dessertTitle,'dessert');
    assert.equal(h.sameFood.foodTitle,'new');
    assert.equal(h.sameFood.foodId,11);
    assert.equal(h.otherFood.foodTitle,'old');
    assert.equal(h.shown,'new');
    assert.equal(h.optionTitle,'new (شناسه 11)');
    assert.equal(h.closed,true);
    assert.equal(h.disabled,false);
});

test('bad IDs, empty or long titles and lack of shared-title confirmation prevent submission', ()=>{
    for (const input of [{rowId:'0'},{planId:''},{title:'  '},{title:'a'.repeat(151)},{confirmed:false}]) {
        const h=harness(input); assert.equal(h.requests.length,0);assert.equal(h.errors.length,1);
    }
    const h=harness({title:'old'});assert.equal(h.requests.length,0);assert.equal(h.closed,true);
});

test('failed save leaves original title and keeps editor open', ()=>{
    for (const opts of [{response:{status:false,message:'invalid'}},{networkError:true}]) {
        const h=harness(opts);assert.equal(h.closed,false);assert.equal(h.shown,'old');
        assert.equal(h.disabled,false);assert.equal(h.saving,false);assert.equal(h.errors.length,1);
    }
});

test('server validates row and current title and explicitly updates only food title and audit fields', ()=>{
    assert.match(controller,/\[HttpPost\]\s*\[ValidateAntiForgeryToken\]\s*public IActionResult UpdateFoodPlanDayFood/);
    const method=manager.split('public BaseResult UpdateFoodPlanDayFood(')[1].split('private string ValidateFoodPlanDay')[0];
    assert.match(method,/x\.Id == foodPlanDayId && x\.FoodPlanId == foodPlanId && x\.IsDeleted != true/);
    assert.match(method,/row == null \|\| row\.FoodId != foodId/);
    assert.match(method,/string\.Equals\(food\.Title, previousTitle, StringComparison\.Ordinal\)/);
    assert.match(method,/!confirmSharedTitleChange/);
    assert.match(method,/UOW\.Food\.Update\(food, x => x\.Title, x => x\.LastEditUserId, x => x\.LastEditDate\)/);
    assert.doesNotMatch(method,/row\.\w+\s*=(?!=)|food\.Id\s*=(?!=)|UOW\.(FoodPlanDay|FoodReserveDetail|QoutaPerson)\.(Update|Remove|Delete)/);
});

test('full edit refuses food ID replacement for an existing current or future reservation', ()=>{
    assert.match(manager,/FPDEdit\.FoodId != model\.FoodId &&\s*UOW\.FoodReserveDetail\.Any\(x => x\.MainFoodId == FPDEdit\.FoodId/);
    assert.match(manager,/x\.DayId == FPDEdit\.DayId && x\.MealId == FPDEdit\.MealId/);
    assert.match(manager,/x\.FoodReserve\.WeekEndDate >= DateTime\.Today/);
});

test('duplicate titles use distinct identifiers in plans and reports without merging reservations', ()=>{
    const operational = read('BlankProject/Areas/FoodPlan/Controllers/OperationalReportsController.cs');
    const reservations = read('BlankProject/Areas/FoodPlan/Controllers/ReservationReportsController.cs');
    const reportView = read('BlankProject/Areas/FoodPlan/Views/ReservationReports/Index.cshtml');
    assert.match(controller,/if \(matches\.Count > 1\)/);
    assert.match(controller,/var existing = matches\.SingleOrDefault\(\)/);
    assert.match(controller,/x\.Title \+ " \(شناسه " \+ x\.Id \+ "\)"/);
    assert.match(source,/foodOptionLabel\(savedTitle, foodId\)/);
    assert.match(operational,/FoodId = item\.detail\.MainFoodId/);
    assert.match(operational,/dated\.GroupBy\(x => new \{ x\.Date, x\.MealId, x\.Meal, x\.FoodId, x\.Food \}\)/);
    assert.match(operational,/FormatFoodTitle\(x\.Key\.Food, x\.Key\.FoodId\), PrintCount = x\.Count\(\)/);
    assert.match(reservations,/detail\.MainFoodId == foodId\.Value/);
    assert.match(reservations,/x\.FoodId, x\.Food, x\.MealId/);
    assert.match(reportView,/شناسه @option\.Id/);
});
