const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const read = file => fs.readFileSync(path.join(__dirname, '..', file), 'utf8');
const store = read('BlankProject/Services/PersonnelPhotos/PersonnelPhotoStore.cs');
const quality = read('BlankProject/Services/PersonnelPhotos/PersonnelPhotoFaceQuality.cs');
const controller = read('BlankProject/Areas/Admin/Controllers/PersonnelPhotosController.cs');
const project = read('BlankProject/Food.csproj');

test('new and replacement photos pass local face quality before becoming permanent', () => {
    const initial = store.slice(store.indexOf('var temporary = Path.Combine(staging'), store.indexOf('private async Task<PersonnelPhoto> ReplaceOwnAsync'));
    const replace = store.slice(store.indexOf('private async Task<PersonnelPhoto> ReplaceOwnAsync'), store.indexOf('private static (string Extension'));
    for (const body of [initial, replace]) {
        assert.match(body, /EnsurePortraitOrientation\(temporary\);\s*PersonnelPhotoFaceQuality\.EnsureFrontal\(temporary, _faceQualityModel, _logger\);/);
        assert(body.indexOf('PersonnelPhotoFaceQuality.EnsureFrontal') < body.indexOf('File.Move(temporary'));
    }
    assert(replace.indexOf('PersonnelPhotoFaceQuality.EnsureFrontal') < replace.indexOf('File.Delete(PhotoPath(existing))'));
    assert.match(controller, /if \(form\.Photo != null\)\s*\{\s*record = await _store\.SaveAsync/);
    assert.match(controller, /catch \(PersonnelPhotoQualityException ex\) \{ ModelState\.AddModelError\("Photo", ex\.Message\); \}/);
    assert(controller.indexOf('_store.SaveAsync') < controller.indexOf('_dataExtractionSync.SyncAsync'));
});

test('quality controls cover face count, roll, side rotation and vertical angle', () => {
    assert.match(quality, /faces\.Empty\(\) \|\| faces\.Rows == 0/);
    assert.match(quality, /faces\.Rows != 1/);
    assert.match(quality, /Math\.Atan2\(dy, dx\)/);
    assert.match(quality, /roll > MaxRollDegrees/);
    assert.match(quality, /Math\.Abs\(Horizontal\(p\[8\], p\[9\]\)\) > MaxNoseOffset/);
    assert.match(quality, /\(noseVertical \/ mouthVertical\) is < 0\.28 or > 0\.80/);
    assert.match(quality, /if \(!File\.Exists\(modelPath\)\)/);
    assert.doesNotMatch(quality, /HttpClient|WebRequest|https?:\/\//);
});

test('exact upstream model and matched native dependencies are included in publish', () => {
    const model = fs.readFileSync(path.join(__dirname, '..', 'BlankProject/Models/FaceQuality/face_detection_yunet_2023mar.onnx'));
    assert.equal(model.length, 232589);
    assert.equal(crypto.createHash('sha256').update(model).digest('hex'), '8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4');
    assert.match(read('BlankProject/Models/FaceQuality/LICENSE.txt'), /MIT License/);
    const managed = project.match(/Include="OpenCvSharp4" Version="([^"]+)"/)[1];
    const native = project.match(/Include="OpenCvSharp4\.runtime\.win" Version="([^"]+)"/)[1];
    assert.equal(managed, native);
    assert.match(project, /Content Include="Models\\FaceQuality\\\*\*" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest"/);
});
