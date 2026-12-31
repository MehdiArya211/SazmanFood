const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const read = p => fs.readFileSync(path.join(__dirname, '..', p), 'utf8');
const source = read('BlankProject/wwwroot/Areas/FoodPlan/FoodPlan.js');
const controller = read('BlankProject/Areas/FoodPlan/Controllers/FoodPlanController.cs');
const manager = read('BLL/FoodPlanBL/FoodPlanDay/FoodPlanDayManager.cs');

function harness({ foodId = '42', rowId = '15', planId = '9', response = {status:true}, networkError = false, cancel = false } = {}) {
    const requests = [], errors = [], notices = [];
    let saving = false, disabled = false, closed = false, shown = 'old';
    const attrs = {'data-row-id':rowId, 'data-food-id':'11'};
    const row = {0:{}, attr(k,v){if(v === undefined)return attrs[k]; attrs[k]=v;},
        find(s){ assert.equal(s,'.meal-food-title'); return {text(v){shown=v;}}; }};
    const form = {0:{},find(){return {val:()=>planId};}};
    const select = {val:()=>foodId,find:()=>({text:()=> 'new'})};
    const editor = {data(k,v){if(v===undefined)return saving; saving=v;},closest:()=>row,
        find(s){if(s==='select')return select;if(s==='.meal-inline-error')return {text:v=>errors.push(v),empty(){}};
        if(s==='button, input, select')return {prop(k,v){disabled=v;}};
        throw Error(s);}};
    const $ = s => {if(s==='.food-plan-day-form')return form;if(s==='#FoodPlanDayId')return {val:()=> '0'};throw Error(s);};
    $.contains = () => true;
    $.post = (url,data,success) => {
        requests.push({url,data});
        if(!networkError)success(response);
        return {fail(fn){if(networkError)fn({});return this;},always(fn){fn();return this;}};
    };
    const ctx = {window:{location:{href:'http://localhost/'}},document:{},controller:'profile', action:'edit',$,showNotification:(...v)=>notices.push(v)};
    vm.runInNewContext(source,ctx);
    const target = {id:15, foodId:11, foodTitle:'old',count:7,dessertTitle:'dessert'};
    const other = {id:16, foodId:11, foodTitle:'old'};
    ctx.foodPlan.foodPlanDay.overview = [{foods:[target,other]}];
    ctx.foodPlan.helpers.getAntiForgeryToken = ()=> 'token';
    ctx.foodPlan.foodPlanDay.closeInlineEditor = ()=> {closed=true;};
    ctx.foodPlan.foodPlanDay.saveInlineEditor(editor);
    return {requests,errors,notices,target,other,closed,shown,disabled,saving};
}

test('inline save sends only the chosen food with row, plan and antiforgery identifiers', ()=>{
    const h = harness();
    assert.equal(h.requests.length,1);
    assert.equal(h.requests[0].url,'/FoodPlan/FoodPlan/UpdateFoodPlanDayFood');
    assert.deepEqual({...h.requests[0].data},{foodPlanId:'9',foodPlanDayId:'15',foodId:'42',previousFoodId:'11',__RequestVerificationToken:'token'});
    assert.equal(h.target.foodTitle,'new');
    assert.equal(h.target.foodId,'42');
    assert.equal(h.target.count,7);
    assert.equal(h.target.dessertTitle,'dessert');
    assert.equal(h.other.foodTitle,'old');
    assert.equal(h.shown,'new');
    assert.equal(h.closed,true);
    assert.equal(h.disabled,false);
});

test('invalid IDs prevent submission and unchanged food closes without a write', ()=>{
    for (const input of [{rowId:'0'},{planId:''},{foodId:'bad'}]) {
        const h=harness(input); assert.equal(h.requests.length,0);assert.equal(h.errors.length,1);
    }
    const h=harness({foodId:'11'});assert.equal(h.requests.length,0);assert.equal(h.closed,true);
});

test('failed saves keep editor open and restore controls without changing the displayed food', ()=>{
    for (const opts of [{response:{status:false,message:'invalid'}},{networkError:true}]) {
        const h=harness(opts);assert.equal(h.closed,false);assert.equal(h.shown,'old');
        assert.equal(h.disabled,false);assert.equal(h.saving,false);assert.equal(h.errors.length,1);
    }
});

test('server validates plan, row, original and replacement food, then updates only allowed fields', ()=>{
    assert.match(controller,/\[HttpPost\]\s*\[ValidateAntiForgeryToken\]\s*public IActionResult UpdateFoodPlanDayFood/);
    assert.match(controller,/foodId = x\.FoodId/);
    const method=manager.split('public BaseResult UpdateFoodPlanDayFood(')[1].split('private string ValidateFoodPlanDay')[0];
    assert.match(method,/x\.Id == foodPlanDayId && x\.FoodPlanId == foodPlanId && x\.IsDeleted != true/);
    assert.match(method,/row\.FoodId != previousFoodId/);
    assert.match(method,/x\.Id == foodId && x\.IsDeleted != true && x\.FoodTypesId == 3/);
    assert.match(method,/base\.Update\(row, x => x\.FoodId, x => x\.LastEditUserId, x => x\.LastEditDate\)/);
    assert.doesNotMatch(method,/row\.(DayId|MealId|Count|FoodPlanId|FoodDesserId|FoodDorchinId)\s*=/);
});
