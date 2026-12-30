const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const read = file => fs.readFileSync(path.join(__dirname, '..', file), 'utf8');
const repository = read('DAL/Food/FoodMang/FoodRepository.cs');

test('food definition passes DataTables global search to the food repository', () => {
    const client = read('BlankProject/wwwroot/Areas/FoodMg/Food.js');
    const controller = read('BlankProject/Areas/FoodMang/FoodManagesController.cs');
    const manager = read('BLL/FoodManag/FoodBL/FoodManager.cs');
    const datatables = read('BLL/DataTable/DataTableManager.cs');
    assert.match(client, /serverSide:\s*true/);
    assert.match(client, /data:\s*"title"/);
    assert.match(client, /\$\.extend\(\{\}, d, filter\.collect\(\)\)/);
    assert.match(datatables, /searchValue\s*=\s*Request\.Form\["search\[value\]"\]/);
    assert.match(controller, /foodManager\.GetDataTableDTO\(searchModel, filters\)/);
    assert.match(manager, /UOW\.Food\.GetDataTableDTO\(searchData, filters\)/);
});

test('title search is applied to the query returned to DataTables', () => {
    assert.match(repository, /var activeFoods = Entities\.Where\(d => d\.IsDeleted == false\)/);
    assert.match(repository, /var matchingFoods = activeFoods/);
    assert.match(repository, /searchData\.searchValue\?\.Trim\(\)/);
    assert.match(repository, /if \(!string\.IsNullOrEmpty\(searchValue\)\)/);
    assert.match(repository, /var srch = searchValue\.Replace\("ي", "ی"\)\.Replace\("ك", "ک"\)/);
    assert.match(repository, /matchingFoods = matchingFoods\.Where\(s => s\.Title != null &&\s*s\.Title\.Replace\("ي", "ی"\)\.Replace\("ك", "ک"\)\.Contains\(srch\)\)/);
    assert.match(repository, /var recordsFiltered = matchingFoods\.DeferredCount\(\)/);
    assert.match(repository, /var recordTotal = activeFoods\.DeferredCount\(\)/);
    assert.match(repository, /var selectedQuery = matchingFoods\.OrderBy/);
    assert.match(repository, /selectedQuery\.Select\(FoodDTO\.Selector\)\.Future\(\)/);
    assert.match(repository, /model\.recordsFiltered = recordsFiltered\.Value/);
});

test('regular pagination and the DataTables All option apply after title filtering', () => {
    assert.match(repository, /matchingFoods\.OrderBy\([^\n]*\)\s*\.Skip\(searchData\.start\)/);
    assert.match(repository, /if \(searchData\.length != -1\)\s*selectedQuery = selectedQuery\.Take\(searchData\.length\)/);
    assert.match(repository, /model\.draw = searchData\.draw/);
});
