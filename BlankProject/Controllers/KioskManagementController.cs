using System.ComponentModel.DataAnnotations;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Food.Hubs.ZP;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Services.SessionServices;

namespace Food.Controllers;

public sealed class KioskManagementController : Controller
{
    private readonly KioskRegistryOptions _options;
    private readonly FaceKioskIdentity _identity;
    private static readonly ConcurrentDictionary<string, (long DeviceId, DateTimeOffset ExpiresAt)> SetupTickets = new();

    public KioskManagementController(KioskRegistryOptions options, FaceKioskIdentity identity)
    {
        _options = options;
        _identity = identity;
    }

    public sealed class DeviceFormModel
    {
        public long Id { get; set; }
        [Required, Display(Name = "عنوان دستگاه")]
        public string? Title { get; set; }
        [Display(Name = "نوع اتصال")]
        public int ConnectType { get; set; }
        [Display(Name = "کلید اتصال")]
        public string? ConnectionKey { get; set; }
        [Display(Name = "برند دستگاه")]
        public int DeviceBrand { get; set; }
        [Display(Name = "نوع SDK")]
        public int SdkType { get; set; }
        [Display(Name = "پورت")]
        public int Port { get; set; }
        [Display(Name = "آدرس IP")]
        public string? Ip { get; set; }
        [Display(Name = "شناسه کیوسک")]
        public int KioskId { get; set; }
        [Display(Name = "شماره سریال")]
        public string? SerialNumber { get; set; }
        [Display(Name = "تأخیر")]
        public int? DelayTime { get; set; }
        [Display(Name = "شناسه فایل")]
        public long? FileForSaveId { get; set; }
        [Display(Name = "شناسه API")]
        public long? ApiId { get; set; }
        [Display(Name = "شناسه پایگاه داده")]
        public long? DBId { get; set; }
        [Display(Name = "حالت‌های شناسایی")]
        public string? EnIdentificationModes { get; set; }
        [Display(Name = "رنگ")]
        public int Color { get; set; }
        [Display(Name = "شناسه یکتا")]
        public Guid Guid { get; set; }
        public DateTime CreateDate { get; set; }
        [Display(Name = "ایجادکننده")]
        public string? CreatedBy { get; set; }
        public DateTime LastModifyDate { get; set; }
        [Display(Name = "آخرین ویرایشگر")]
        public string? LastModifyBy { get; set; }
    }

    public sealed class IndexModel
    {
        public IReadOnlyList<DeviceFormModel> Devices { get; init; } = [];
        public DeviceFormModel? Editing { get; init; }
        public long? PairedDeviceId { get; init; }
        public IReadOnlyList<FaceKioskIdentity.DeviceOption> PairOptions { get; init; } = [];
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DownloadPrintLauncher(string browser, long deviceRecordId)
    {
        if (!HasKioskManagementPermission()) return Forbid();
        var isEdge = string.Equals(browser, "edge", StringComparison.OrdinalIgnoreCase);
        if (!isEdge && !string.Equals(browser, "chrome", StringComparison.OrdinalIgnoreCase))
            return BadRequest("مرورگر انتخاب‌شده معتبر نیست.");
        var device = (await _identity.GetDevicesAsync(_options.ConnectionString!, HttpContext.RequestAborted))
            .FirstOrDefault(x => x.Id == deviceRecordId);
        if (device == null || device.KioskId is < 100000 or > 999999)
            return BadRequest("دستگاه انتخاب‌شده یا شناسه شش‌رقمی آن معتبر نیست.");

        var loginUrl = Url.Action("IndexZP", "Authentication", new { area = "" }, Request.Scheme);
        if (string.IsNullOrWhiteSpace(loginUrl))
            return StatusCode(StatusCodes.Status500InternalServerError);

        foreach (var old in SetupTickets.Where(x => x.Value.ExpiresAt < DateTimeOffset.UtcNow))
            SetupTickets.TryRemove(old.Key, out _);
        var setupToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        SetupTickets[setupToken] = (deviceRecordId, DateTimeOffset.UtcNow.AddMinutes(15));
        var setupUrl = Url.Action(nameof(ActivatePrintLauncher), "KioskManagement",
            new { area = "", token = setupToken }, Request.Scheme)!;

        // Edge kiosk runs InPrivate and loses the protected kiosk pairing cookie on exit.
        // A persistent profile plus the Edge silent-print policy keeps pairing across launches.
        var safeUrl = loginUrl.Replace("%", "%%").Replace("\"", "");
        var safeSetupUrl = setupUrl.Replace("%", "%%").Replace("\"", "");
        var executable = isEdge ? "msedge.exe" : "chrome.exe";
        var installDirectory = isEdge ? "Microsoft\\Edge" : "Google\\Chrome";
        var profile = (isEdge ? "KioskEdge-" : "KioskChrome-") + deviceRecordId;
        var launchOptions = isEdge
            ? "--no-first-run --new-window \"%START_URL%\""
            : "--no-first-run --kiosk --kiosk-printing \"%START_URL%\"";
        var printerSetup = """
            $ErrorActionPreference = 'Stop'
            try {
                $printers = @(Get-CimInstance Win32_Printer | Where-Object { $_.Name -notmatch 'Microsoft Print to PDF|Microsoft XPS|OneNote|Fax|PDF|XPS' })
                if ($printers.Count -eq 0) { Write-Host 'No ticket printer is installed. Install the printer and try again.'; exit 1 }
                $selected = $printers | Where-Object { $_.Default } | Select-Object -First 1
                if (-not $selected -and $printers.Count -eq 1) { $selected = $printers[0] }
                if (-not $selected) {
                    for ($i = 0; $i -lt $printers.Count; $i++) { Write-Host "$(($i + 1)). $($printers[$i].Name)" }
                    $choice = 0
                    $answer = Read-Host 'Enter the number of the ticket printer'
                    if (-not [int]::TryParse($answer, [ref]$choice) -or $choice -lt 1 -or $choice -gt $printers.Count) { exit 1 }
                    $selected = $printers[$choice - 1]
                }
                if (-not $selected.Default) { (New-Object -ComObject WScript.Network).SetDefaultPrinter($selected.Name) }
                Write-Host "Ticket printer: $($selected.Name)"
            } catch { Write-Host "Printer setup failed: $($_.Exception.Message)"; exit 1 }
            """;
        if (isEdge)
            printerSetup += "\n" + EdgeSilentPolicySetup;
        var encodedPrinterSetup = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(printerSetup));
        var launcher = "@echo off\r\n" +
            "setlocal\r\n" +
            "set \"KIOSK_URL=" + safeUrl + "\"\r\n" +
            "set \"SETUP_URL=" + safeSetupUrl + "\"\r\n" +
            "set \"KIOSK_PROFILE=%LocalAppData%\\SazmanFood\\" + profile + "\"\r\n" +
            "powershell.exe -NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encodedPrinterSetup + "\r\n" +
            "if errorlevel 1 (pause & exit /b 1)\r\n" +
            "set \"BROWSER_EXE=%ProgramFiles%\\" + installDirectory + "\\Application\\" + executable + "\"\r\n" +
            "if not exist \"%BROWSER_EXE%\" set \"BROWSER_EXE=%ProgramFiles(x86)%\\" + installDirectory + "\\Application\\" + executable + "\"\r\n" +
            "if not exist \"%BROWSER_EXE%\" set \"BROWSER_EXE=%LocalAppData%\\" + installDirectory + "\\Application\\" + executable + "\"\r\n" +
            "if not exist \"%BROWSER_EXE%\" (\r\n" +
            "  echo " + (isEdge ? "Microsoft Edge" : "Google Chrome") + " was not found on this kiosk.\r\n" +
            "  pause\r\n" +
            "  exit /b 1\r\n" +
            ")\r\n" +
            "set \"START_URL=%SETUP_URL%\"\r\n" +
            "start \"\" \"%BROWSER_EXE%\" --user-data-dir=\"%KIOSK_PROFILE%\" " + launchOptions + "\r\n" +
            "endlocal\r\n";

        Response.Headers["Cache-Control"] = "no-store";
        return File(System.Text.Encoding.ASCII.GetBytes(launcher),
            "application/octet-stream", isEdge ? "SazmanFood-Edge-Setup.cmd" : "SazmanFood-Chrome-Setup.cmd");
    }

    private const string EdgeSilentPolicySetup = """
        $edgeCandidates = @(
            "${env:ProgramFiles}\Microsoft\Edge\Application\msedge.exe",
            "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
            "${env:LocalAppData}\Microsoft\Edge\Application\msedge.exe"
        )
        $edgePath = $edgeCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
        if (-not $edgePath) { Write-Host 'Microsoft Edge is not installed.'; exit 1 }
        if ((Get-Item $edgePath).VersionInfo.FileMajorPart -lt 144) {
            Write-Host 'Silent printing requires Microsoft Edge version 144 or newer. Update Edge and retry.'
            exit 1
        }
        try {
            $policyPath = 'HKCU:\Software\Policies\Microsoft\Edge'
            New-Item -Path $policyPath -Force | Out-Null
            New-ItemProperty -Path $policyPath -Name 'SilentPrintingEnabled' -Value 1 -PropertyType DWord -Force | Out-Null
            New-ItemProperty -Path $policyPath -Name 'PrintPreviewUseSystemDefaultPrinter' -Value 1 -PropertyType DWord -Force | Out-Null
            Write-Host 'Edge silent printing enabled for this Windows account. Close all Edge windows and reopen Edge if print preview still appears.'
        } catch { Write-Host "Edge policy setup failed: $($_.Exception.Message)"; exit 1 }
        """;

    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult DownloadEdgeSilentPrintSetup()
    {
        if (!HasKioskManagementPermission()) return Forbid();
        var setup = """
            $ErrorActionPreference = 'Stop'
            try {
                $printers = @(Get-CimInstance Win32_Printer | Where-Object { $_.Name -notmatch 'Microsoft Print to PDF|Microsoft XPS|OneNote|Fax|PDF|XPS' })
                if ($printers.Count -eq 0) { Write-Host 'Install the ticket printer on this computer first.'; exit 1 }
                $bixolon = @($printers | Where-Object { $_.Name -like 'BIXOLON SRP-E300*' })
                if ($bixolon.Count -eq 1) { $selected = $bixolon[0] }
                elseif ($printers.Count -eq 1) { $selected = $printers[0] }
                else {
                    for ($i = 0; $i -lt $printers.Count; $i++) { Write-Host "$(($i + 1)). $($printers[$i].Name)" }
                    $answer = Read-Host 'Enter the number of the ticket printer'
                    $choice = 0
                    if (-not [int]::TryParse($answer, [ref]$choice) -or $choice -lt 1 -or $choice -gt $printers.Count) { exit 1 }
                    $selected = $printers[$choice - 1]
                }
                if (-not $selected.Default) { (New-Object -ComObject WScript.Network).SetDefaultPrinter($selected.Name) }
                Write-Host "Default ticket printer: $($selected.Name)"
            } catch { Write-Host "Printer setup failed: $($_.Exception.Message)"; exit 1 }
            """ + "\n" + EdgeSilentPolicySetup;
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(setup));
        var batch = "@echo off\r\n" +
            "powershell.exe -NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded + "\r\n" +
            "if errorlevel 1 (echo Setup failed. & pause & exit /b 1)\r\n" +
            "echo Setup complete. Close all Edge windows, reopen your reservation page, and test printing.\r\n" +
            "echo Check edge://policy for SilentPrintingEnabled = true if the dialog remains.\r\n" +
            "pause\r\n";
        return File(System.Text.Encoding.ASCII.GetBytes(batch), "application/octet-stream",
            "SazmanFood-Enable-Edge-Silent-Print.cmd");
    }

    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult ActivatePrintLauncher(string token)
    {
        if (!string.IsNullOrWhiteSpace(token) && SetupTickets.TryRemove(token, out var ticket) &&
            ticket.ExpiresAt >= DateTimeOffset.UtcNow)
        {
            _identity.PairBrowser(HttpContext, ticket.DeviceId);
            return RedirectToAction("IndexZP", "Authentication", new { area = "" });
        }

        if (_identity.GetPairedDeviceRecordId(HttpContext).HasValue)
            return RedirectToAction("IndexZP", "Authentication", new { area = "" });

        Response.StatusCode = StatusCodes.Status410Gone;
        return Content("مهلت راه‌اندازی این کیوسک تمام شده است. مدیر سامانه باید فایل راه‌انداز تازه‌ای از مدیریت کیوسک‌ها دانلود کند.",
            "text/plain; charset=utf-8");
    }

    [HttpGet]
    public async Task<IActionResult> Index(long? editId, CancellationToken cancellationToken)
    {
        if (!HasKioskManagementPermission()) return Forbid();
        try
        {
            var devices = await LoadDevicesAsync(cancellationToken);
            var editing = editId.HasValue ? devices.FirstOrDefault(x => x.Id == editId.Value) : null;
            if (editId.HasValue && editing is null)
            {
                TempData["KioskError"] = "رکورد دستگاه پیدا نشد.";
            }
            return View(new IndexModel
            {
                Devices = devices,
                Editing = editing ?? new DeviceFormModel { Port = 5443, CreateDate = DateTime.Now, LastModifyDate = DateTime.Now, Guid = Guid.NewGuid() },
                PairedDeviceId = _identity.GetPairedDeviceRecordId(HttpContext),
                PairOptions = await _identity.GetDevicesAsync(_options.ConnectionString!, cancellationToken)
            });
        }
        catch (Exception ex)
        {
            TempData["KioskError"] = "خواندن اطلاعات بانک دستگاه‌ها انجام نشد: " + ex.Message;
            return View(new IndexModel
            {
                Editing = new DeviceFormModel { Port = 5443, CreateDate = DateTime.Now, LastModifyDate = DateTime.Now, Guid = Guid.NewGuid() },
                PairedDeviceId = _identity.GetPairedDeviceRecordId(HttpContext)
            });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PairBrowser(long deviceRecordId, CancellationToken cancellationToken)
    {
        if (!HasKioskManagementPermission()) return Forbid();
        try
        {
            var device = (await _identity.GetDevicesAsync(_options.ConnectionString!, cancellationToken))
                .FirstOrDefault(x => x.Id == deviceRecordId);
            if (device is null || device.KioskId <= 0)
            {
                TempData["KioskError"] = "دستگاه انتخاب‌شده پیدا نشد یا شناسه کیوسک آن معتبر نیست.";
            }
            else
            {
                _identity.PairBrowser(HttpContext, deviceRecordId);
                TempData["KioskMessage"] = $"این مرورگر به «{device.Title}» متصل شد. شناسه کیوسک: {device.KioskId}";
            }
        }
        catch (Exception ex)
        {
            TempData["KioskError"] = "اتصال مرورگر به دستگاه انجام نشد: " + ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(DeviceFormModel model, CancellationToken cancellationToken)
    {
        if (!HasKioskManagementPermission()) return Forbid();
        if (!ModelState.IsValid || model.KioskId <= 0)
        {
            TempData["KioskError"] = "عنوان دستگاه و شناسه کیوسک معتبر را وارد کنید.";
            return model.Id > 0
                ? RedirectToAction(nameof(Index), new { editId = model.Id })
                : RedirectToAction(nameof(Index));
        }

        try
        {
            await SaveDeviceAsync(model, cancellationToken);
            TempData["KioskMessage"] = model.Id > 0 ? "اطلاعات دستگاه ذخیره شد." : "دستگاه جدید ثبت شد.";
        }
        catch (Exception ex)
        {
            TempData["KioskError"] = "ذخیره اطلاعات دستگاه انجام نشد: " + ex.Message;
            return model.Id > 0
                ? RedirectToAction(nameof(Index), new { editId = model.Id })
                : RedirectToAction(nameof(Index));
        }
        return RedirectToAction(nameof(Index));
    }

    private bool HasKioskManagementPermission()
    {
        var user = HttpContext.Session.GetUser();
        return user?.IsEnabled == true && user.Menus?.Any(menu =>
            string.IsNullOrWhiteSpace(menu.Area) &&
            string.Equals(menu.Controller, "kioskmanagement", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(menu.Action, "index", StringComparison.OrdinalIgnoreCase)) == true;
    }

    private async Task<List<DeviceFormModel>> LoadDevicesAsync(CancellationToken cancellationToken)
    {
        var rows = new List<DeviceFormModel>();
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Title, ConnectType, ConnectionKey, DeviceBrand, SdkType, Port, Ip, KioskId, SerialNumber, DelayTime, FileForSaveId, ApiId, DBId, EnIdentificationModes, Color, Guid, CreateDate, CreatedBy, LastModifyDate, LastModifyBy FROM dbo.Devices ORDER BY Title, Id";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new DeviceFormModel
            {
                Id = reader.GetInt64(0), Title = Text(reader, 1), ConnectType = reader.GetInt32(2), ConnectionKey = Text(reader, 3),
                DeviceBrand = reader.GetInt32(4), SdkType = reader.GetInt32(5), Port = reader.GetInt32(6), Ip = Text(reader, 7),
                KioskId = reader.GetInt32(8), SerialNumber = Text(reader, 9), DelayTime = NullableInt(reader, 10),
                FileForSaveId = NullableLong(reader, 11), ApiId = NullableLong(reader, 12), DBId = NullableLong(reader, 13),
                EnIdentificationModes = Text(reader, 14), Color = reader.GetInt32(15), Guid = reader.GetGuid(16),
                CreateDate = reader.GetDateTime(17), CreatedBy = Text(reader, 18), LastModifyDate = reader.GetDateTime(19),
                LastModifyBy = Text(reader, 20)
            });
        }
        return rows;
    }

    private async Task SaveDeviceAsync(DeviceFormModel model, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        if (model.Id > 0)
        {
            command.CommandText = "UPDATE dbo.Devices SET Title=@Title, ConnectType=@ConnectType, ConnectionKey=@ConnectionKey, DeviceBrand=@DeviceBrand, SdkType=@SdkType, Port=@Port, Ip=@Ip, KioskId=@KioskId, SerialNumber=@SerialNumber, DelayTime=@DelayTime, FileForSaveId=@FileForSaveId, ApiId=@ApiId, DBId=@DBId, EnIdentificationModes=@EnIdentificationModes, Color=@Color, LastModifyDate=SYSDATETIME(), LastModifyBy=@LastModifyBy WHERE Id=@Id";
            command.Parameters.AddWithValue("@Id", model.Id);
        }
        else
        {
            command.CommandText = "INSERT INTO dbo.Devices (Title, ConnectType, ConnectionKey, DeviceBrand, SdkType, Port, Ip, KioskId, SerialNumber, DelayTime, FileForSaveId, ApiId, DBId, EnIdentificationModes, Color, Guid, CreateDate, CreatedBy, LastModifyDate, LastModifyBy) VALUES (@Title, @ConnectType, @ConnectionKey, @DeviceBrand, @SdkType, @Port, @Ip, @KioskId, @SerialNumber, @DelayTime, @FileForSaveId, @ApiId, @DBId, @EnIdentificationModes, @Color, @Guid, SYSDATETIME(), @CreatedBy, SYSDATETIME(), @LastModifyBy)";
            command.Parameters.AddWithValue("@Guid", model.Guid == Guid.Empty ? Guid.NewGuid() : model.Guid);
            AddNullable(command, "@CreatedBy", model.CreatedBy);
        }
        command.Parameters.AddWithValue("@Title", model.Title!.Trim());
        command.Parameters.AddWithValue("@ConnectType", model.ConnectType);
        AddNullable(command, "@ConnectionKey", model.ConnectionKey);
        command.Parameters.AddWithValue("@DeviceBrand", model.DeviceBrand);
        command.Parameters.AddWithValue("@SdkType", model.SdkType);
        command.Parameters.AddWithValue("@Port", model.Port);
        AddNullable(command, "@Ip", model.Ip);
        command.Parameters.AddWithValue("@KioskId", model.KioskId);
        AddNullable(command, "@SerialNumber", model.SerialNumber);
        AddNullable(command, "@DelayTime", model.DelayTime);
        AddNullable(command, "@FileForSaveId", model.FileForSaveId);
        AddNullable(command, "@ApiId", model.ApiId);
        AddNullable(command, "@DBId", model.DBId);
        AddNullable(command, "@EnIdentificationModes", model.EnIdentificationModes);
        command.Parameters.AddWithValue("@Color", model.Color);
        AddNullable(command, "@LastModifyBy", model.LastModifyBy);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddNullable(SqlCommand command, string name, object? value) =>
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);
    private static string? Text(SqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    private static int? NullableInt(SqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    private static long? NullableLong(SqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);
}
