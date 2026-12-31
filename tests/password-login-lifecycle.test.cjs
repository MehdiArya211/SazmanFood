const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const read = p => fs.readFileSync(path.join(__dirname, '..', p), 'utf8');
const auth = read('BLL/AuthSystem/Auth/AuthManager.cs');
const manager = read('BLL/AuthSystem/User/UserManager.cs');
const provision = read('BLL/ReservationUsers/ReservationUserProvisioningManager.cs');
const importCode = read('BlankProject/Areas/AuthSystem/Controllers/UsersController.cs');
const profile = read('BlankProject/Areas/Admin/Controllers/ProfileController.cs');
const view = read('BlankProject/Areas/Admin/Views/Profile/ChangePassword.cshtml');
const login = read('BlankProject/Views/Authentication/Index.cshtml');
const credential = read('Utilities/Extentions/PasswordCredential.cs');
const history = read('BLL/AuthSystem/UserPasswordHistory/UserPasswordHistoryManager.cs');

test('all create, reset and password change paths use the versioned verifier-compatible hash', () => {
    assert.match(provision, /Password = PasswordCredential\.Create\(personCode\)/);
    assert.match(manager, /Password = PasswordCredential\.Create\(initialPassword\)/);
    assert.match(manager, /user\.Password = PasswordCredential\.Create\(personnelCode\)/);
    assert.match(manager, /user\.Password = PasswordCredential\.Create\(model\.Password\)/);
    assert.match(manager, /PasswordCredential\.Verify\(user\.Password, enteredOldPassword\)/);
    assert.doesNotMatch(manager, /\.GetHash\(/);
    assert.match(credential, /PasswordHasher<object>/);
    assert.match(credential, /IterationCount = 220_000/);
    assert.match(credential, /LegacyEquals\(stored, entered\.GetHash\(\)\)/);
    assert.match(history, /Password = PasswordCredential\.Create\(normalizedPassword\)/);
});

test('password login verifies stored hash in memory and initial-code fallback is gated', () => {
    const method = auth.split('public BaseResult Login(string')[1].split('public UserSessionDTO LoginWithFaceZP')[0];
    assert.match(method, /VerifyPasswordAccount\(Username, Password\)/);
    assert.match(method, /PasswordCredential\.Verify\(account\.Password, password\)/);
    assert.match(method, /!account\.PasswordIsChanged && account\.RoleId == RoleConstant\.MealBooker/);
    assert.match(method, /PasswordCredential\.Verify\(account\.Password, account\.Username\)/);
    assert.match(method, /candidates\.Count == 1/);
    assert.doesNotMatch(method, /x\.Password\s*==/);
    assert.match(method, /x\.IsDeleted == false/);
    assert.match(method, /if \(!user\.IsEnabled\)/);
});

test('text Excel codes preserve zeros and fractional code is not truncated into another account', () => {
    const method = importCode.split('private static string NormalizePersonCode')[1].split('private bool CanImport')[0];
    assert.match(method, /normalized\[\.\.dot\]/);
    assert.match(method, /All\(c => c == '0'\)/);
    assert.doesNotMatch(method, /decimal\.Truncate|decimal\.TryParse/);
    assert.match(importCode, /var canonicalCode = personCode\.TrimStart\('0'\)/);
    assert.match(importCode, /seen\.Add\(canonicalCode\)/);
    assert.match(importCode, /EnsureReservationUser\(\s*null, personCode/);
});

test('browser-native password form includes username, old/new autocomplete and redirect, no credential echo', () => {
    assert.match(view, /class="change-pass-form" autocomplete="on"/);
    assert.doesNotMatch(view, /onsubmit="return user\.profileChangePassword\.save/);
    assert.match(view, /name="username" value="@ViewBag\.Username"[^>]*autocomplete="username"/);
    assert.match(view, /asp-for="OldPassword"[^>]*autocomplete="current-password"/);
    assert.match(view, /asp-for="Password"[^>]*autocomplete="new-password"/);
    assert.match(login, /autocomplete="username"/);
    assert.match(login, /autocomplete="current-password"/);
    assert.match(profile, /model\.Id = currentUser\.Id/);
    assert.match(profile, /return RedirectToAction\(nameof\(ChangePassword\)\)/);
    assert.match(profile, /new UserProfileChangePasswordDTO \{ Id = id, PasswordIsChanged = passwordIsChanged \}/);
    assert.match(profile, /\[ValidateAntiForgeryToken\]/);
});

test('C# region directives remain balanced in authentication manager', () => {
    assert.equal((auth.match(/^\s*#region\b/gm)||[]).length,(auth.match(/^\s*#endregion\b/gm)||[]).length);
});
