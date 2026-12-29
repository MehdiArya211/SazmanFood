const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const read = p => fs.readFileSync(path.join(__dirname, '..', p), 'utf8');
const dir = 'Infrastracture/Migrations/';
const old = read(dir + '20261219095148_mig_x1.cs');
const latest = read(dir + '20261229130000_EnsureRuntimeConstants.cs');
const snapshot = read(dir + 'ApplicationContextModelSnapshot.cs');
const designer = read(dir + '20261229130000_EnsureRuntimeConstants.Designer.cs');
const constantBlock = model => model.split('modelBuilder.Entity("Domain.Entities.Constant", b =>')[1]
    .split('modelBuilder.Entity(')[0];

test('runtime constants migrations use type and database-generated identity, not fixed Id', () => {
    for (const migration of [old, latest]) {
        assert.match(migration, /INSERT INTO \[dbo\]\.\[Constants\] \(\[CreateDate\], \[IsDeleted\], \[Title\], \[Type\], \[Value\]\)/);
        assert.match(migration, /WHERE NOT EXISTS\s*\(/);
        assert.match(migration, /existing\.\[Type\] = seed\.\[Type\]/);
        assert.match(migration, /existing\.\[IsDeleted\] = 0 OR existing\.\[IsDeleted\] IS NULL/);
        assert.doesNotMatch(migration, /\b(?:InsertData|DeleteData|UpdateData|DELETE FROM|UPDATE \[dbo\]|IDENTITY_INSERT)\b/i);
    }
    const types = migration => Array.from(migration.matchAll(/\((\d+), N'/g), match => +match[1]);
    assert.deepEqual(types(old), [11]);
    assert.deepEqual(types(latest), [11, 12, 13, 14, 15, 16]);
});

test('runtime settings no longer participate in HasData or the latest snapshot', () => {
    const seed = read('Infrastracture/Data/SeedData.cs');
    assert.match(seed, /constantTypes\.Where\(x => x\.Id >= 0 && x\.Id <= 10\)/);
    assert.deepEqual(Array.from(constantBlock(snapshot).matchAll(/Type = (\d+)/g), match => +match[1]),
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
    assert.equal(constantBlock(snapshot), constantBlock(designer));
    assert.match(designer, /\[Migration\("20261229130000_EnsureRuntimeConstants"\)\]/);
});

test('DayType keeps the Normal database default and explicit sentinel', () => {
    const context = read('Infrastracture/Data/ApplicationContext.cs');
    assert.match(context, /HasDefaultValue\(DayType\.Normal\)\s*\.HasSentinel\(DayType\.Normal\)/);
    for (const model of [snapshot, designer]) {
        assert.match(model, /Property<int>\("DayType"\)\s*\.ValueGeneratedOnAdd\(\)\s*\.HasColumnType\("int"\)\s*\.HasDefaultValue\(1\)\s*\.HasSentinel\(1\)/);
    }
});
