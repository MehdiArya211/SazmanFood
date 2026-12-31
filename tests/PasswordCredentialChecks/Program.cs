using Utilities;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("Failed: " + name);
    Console.WriteLine("PASS: " + name);
}

const string code = "00123456";
const string changed = "Test!Abc42";
var first = PasswordCredential.Create(code);
var second = PasswordCredential.Create(code);
Check(first != second, "unique salts");
Check(first.Length <= 150 && first.All(c => c >= 32 && c <= 126), "fits existing Password column as printable text");
Check(PasswordCredential.Verify(first, code), "Excel initial password");
Check(PasswordCredential.Verify(first, "۰۰۱۲۳۴۵۶"), "Persian digits");
Check(PasswordCredential.Verify(first, "٠٠١٢٣٤٥٦"), "Arabic digits");
Check(!PasswordCredential.Verify(first, "123456"), "leading zeros preserved in stored credential");
Check(!PasswordCredential.Verify(first, "bad"), "wrong password rejected");
var changedHash = PasswordCredential.Create(changed);
Check(PasswordCredential.Verify(changedHash, changed), "changed password accepted");
Check(!PasswordCredential.Verify(changedHash, code), "initial code rejected after change");
Check(PasswordCredential.Verify(changed.GetHash(), changed), "legacy SHA512/ASCII retained");
Check(PasswordCredential.Verify("Test!Abc۴۲".GetHash(), "Test!Abc۴۲"), "legacy raw digits retained");
Check(!PasswordCredential.Verify("identity-v3$not-base64", changed), "malformed hash rejected");
Check(!PasswordCredential.Verify(null, changed), "null hash rejected");
