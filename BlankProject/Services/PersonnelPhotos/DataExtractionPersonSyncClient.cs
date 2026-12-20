using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using BLL.Interface;
using Food.Models.PersonnelPhotos;

namespace Food.Services.PersonnelPhotos;

/// <summary>
/// ثبت/ویرایش پرسنل و عکس در نرم‌افزار تخلیه.
/// IdentificationMode عکس = 50، Access عادی = 0.
/// </summary>
public sealed class DataExtractionPersonSyncClient
{
    public const string FoodPersonnelChartName = "پرسنل تغذیه";
    public const int PhotoIdentificationMode = 50;
    public const int NormalUserAccess = 0;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConstantManager _constantManager;
    private readonly ILogger<DataExtractionPersonSyncClient> _logger;

    public DataExtractionPersonSyncClient(
        IHttpClientFactory httpClientFactory,
        IConstantManager constantManager,
        ILogger<DataExtractionPersonSyncClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _constantManager = constantManager;
        _logger = logger;
    }

    public async Task<DataExtractionSyncResult> SyncAsync(
        PersonnelPhoto record,
        string photoPath,
        CancellationToken cancellationToken)
    {
        var settings = _constantManager.GetDataExtractionApiSettings();
        if (string.IsNullOrWhiteSpace(settings.BaseUrl) ||
            string.IsNullOrWhiteSpace(settings.Username) ||
            string.IsNullOrWhiteSpace(settings.Password))
        {
            return DataExtractionSyncResult.Fail(
                "آدرس یا حساب کاربری نرم‌افزار تخلیه در تنظیمات تغذیه تکمیل نشده است.");
        }

        if (!Uri.TryCreate(settings.BaseUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var baseUri))
            return DataExtractionSyncResult.Fail("آدرس پایه نرم‌افزار تخلیه معتبر نیست.");

        string profilePicture;
        try
        {
            var bytes = await File.ReadAllBytesAsync(photoPath, cancellationToken);
            if (bytes.Length == 0)
                return DataExtractionSyncResult.Fail("فایل عکس برای ارسال به نرم‌افزار تخلیه خالی است.");
            profilePicture = Convert.ToBase64String(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not read personnel photo for DataExtraction sync. PhotoId: {PhotoId}", record.Id);
            return DataExtractionSyncResult.Fail("خواندن عکس برای ارسال به نرم‌افزار تخلیه انجام نشد.");
        }

        var client = _httpClientFactory.CreateClient(nameof(DataExtractionPersonSyncClient));
        client.BaseAddress = baseUri;
        client.Timeout = TimeSpan.FromSeconds(60);

        try
        {
            var token = await LoginAsync(client, settings.Username, settings.Password, cancellationToken);
            if (string.IsNullOrWhiteSpace(token))
                return DataExtractionSyncResult.Fail("ورود به نرم‌افزار مدیریت یکپارچه دستگاه‌ها ناموفق بود.");

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var existing = await FindPersonAsync(client, record.PersonnelCode, cancellationToken);
            if (existing != null && ReadLong(existing, "id") > 0)
            {
                var updateResult = await UpdatePersonAsync(
                    client, existing, record, profilePicture, cancellationToken);
                if (!updateResult.Success)
                    return updateResult;

                var chartResult = await EnsureOnFoodChartAsync(
                    client, record, profilePicture, cancellationToken);
                if (!chartResult.Success)
                {
                    return DataExtractionSyncResult.Ok(
                        "کاربر در نرم‌افزار مدیریت یکپارچه دستگاه‌ها ویرایش شد؛ اما قرار گرفتن روی چارت «پرسنل تغذیه» انجام نشد.");
                }

                return DataExtractionSyncResult.Ok(
                    "کاربر در نرم‌افزار مدیریت یکپارچه دستگاه‌ها ویرایش شد.");
            }

            return await CreatePersonAsync(client, record, profilePicture, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DataExtraction personnel sync failed. PhotoId: {PhotoId}", record.Id);
            return DataExtractionSyncResult.Fail(
                "ارتباط با نرم‌افزار مدیریت یکپارچه دستگاه‌ها برقرار نشد.");
        }
    }

    private async Task<string?> LoginAsync(
        HttpClient client,
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(new { Username = username, Password = password }, JsonOptions),
            Encoding.UTF8,
            "application/json");
        using var response = await client.PostAsync("Api/V1/Account/LoginUser", content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "DataExtraction login HTTP {Status}. Body: {Body}",
                (int)response.StatusCode, Truncate(body));
            return null;
        }

        var auth = JsonSerializer.Deserialize<AuthResponseDto>(body, JsonOptions);
        if (auth == null || (!auth.IsAuthSuccessful && string.IsNullOrWhiteSpace(auth.Token)))
        {
            _logger.LogWarning("DataExtraction login rejected. Message: {Message}", auth?.Message);
            return null;
        }

        return auth.Token;
    }

    private async Task<JsonObject?> FindPersonAsync(
        HttpClient client,
        string personnelCode,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(
            "Api/V1/Person/GetPersonByEnrollId/" + Uri.EscapeDataString(personnelCode),
            cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "DataExtraction GetPersonByEnrollId HTTP {Status}. Code: {Code}, Body: {Body}",
                (int)response.StatusCode, personnelCode, Truncate(body));
            return null;
        }

        try
        {
            // JsonNode keeps enum strings (e.g. enDeviceBrand:"Timmy") without Int32 coercion.
            if (JsonNode.Parse(body) is not JsonObject node)
                return null;
            if (ReadLong(node, "id") <= 0)
                return null;
            RemoveProperty(node, "thumbnail");
            RemoveProperty(node, "profilePicture");
            return node;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "DataExtraction GetPersonByEnrollId JSON parse failed. Code: {Code}", personnelCode);
            return null;
        }
    }

    private async Task<DataExtractionSyncResult> CreatePersonAsync(
        HttpClient client,
        PersonnelPhoto record,
        string profilePicture,
        CancellationToken cancellationToken)
    {
        var payload = new[]
        {
            new
            {
                FirstName = record.FirstName,
                LastName = record.LastName,
                PersonnelCode = record.PersonnelCode,
                ProfilePicture = profilePicture,
                ChartName = FoodPersonnelChartName,
                Access = NormalUserAccess,
                IdentificationModes = new[] { PhotoIdentificationMode }
            }
        };

        using var content = new StringContent(
            JsonSerializer.Serialize(payload, JsonOptions),
            Encoding.UTF8,
            "application/json");
        using var response = await client.PostAsync("Api/V1/Person/CreatePersonRange", content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "DataExtraction CreatePersonRange HTTP {Status}. PhotoId: {PhotoId}, Body: {Body}",
                (int)response.StatusCode, record.Id, Truncate(body));
            return DataExtractionSyncResult.Fail(
                "ثبت در نرم‌افزار مدیریت یکپارچه دستگاه‌ها ناموفق بود.");
        }

        var results = JsonSerializer.Deserialize<List<CommandResponseDto>>(body, JsonOptions);
        var first = results?.FirstOrDefault();
        if (first == null)
            return DataExtractionSyncResult.Fail("پاسخ نرم‌افزار تخلیه معتبر نبود.");

        if (first.Success || IsAlreadyOnFoodChart(first))
        {
            return DataExtractionSyncResult.Ok(
                "کاربر در نرم‌افزار مدیریت یکپارچه دستگاه‌ها ثبت شد.");
        }

        var detail = first.Errors?.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                     ?? first.Message
                     ?? "ثبت در نرم‌افزار مدیریت یکپارچه دستگاه‌ها ناموفق بود.";
        _logger.LogWarning(
            "DataExtraction CreatePersonRange rejected. PhotoId: {PhotoId}, Message: {Message}",
            record.Id, detail);
        return DataExtractionSyncResult.Fail(detail);
    }

    private async Task<DataExtractionSyncResult> UpdatePersonAsync(
        HttpClient client,
        JsonObject existing,
        PersonnelPhoto record,
        string profilePicture,
        CancellationToken cancellationToken)
    {
        // Keep original JSON shape (string enums, fingers, …) and only override food fields.
        SetProperty(existing, "firstName", record.FirstName);
        SetProperty(existing, "lastName", record.LastName);
        SetProperty(existing, "personnelCode", record.PersonnelCode);
        SetProperty(existing, "profilePicture", profilePicture);
        SetProperty(existing, "access", NormalUserAccess);
        EnsurePhotoIdentificationMode(existing);

        using var content = new StringContent(existing.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await client.PutAsync("Api/V1/Person/EditPerson", content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "DataExtraction EditPerson HTTP {Status}. PhotoId: {PhotoId}, Body: {Body}",
                (int)response.StatusCode, record.Id, Truncate(body));
            return DataExtractionSyncResult.Fail(
                "ویرایش در نرم‌افزار مدیریت یکپارچه دستگاه‌ها ناموفق بود.");
        }

        var result = JsonSerializer.Deserialize<CommandResponseDto>(body, JsonOptions);
        if (result?.Success == true)
            return DataExtractionSyncResult.Ok(result.Message ?? "ویرایش انجام شد.");

        var detail = result?.Errors?.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                     ?? result?.Message
                     ?? "ویرایش در نرم‌افزار مدیریت یکپارچه دستگاه‌ها ناموفق بود.";
        _logger.LogWarning(
            "DataExtraction EditPerson rejected. PhotoId: {PhotoId}, Message: {Message}",
            record.Id, detail);
        return DataExtractionSyncResult.Fail(detail);
    }

    private async Task<DataExtractionSyncResult> EnsureOnFoodChartAsync(
        HttpClient client,
        PersonnelPhoto record,
        string profilePicture,
        CancellationToken cancellationToken)
    {
        var payload = new[]
        {
            new
            {
                FirstName = record.FirstName,
                LastName = record.LastName,
                PersonnelCode = record.PersonnelCode,
                ProfilePicture = profilePicture,
                ChartName = FoodPersonnelChartName,
                Access = NormalUserAccess,
                IdentificationModes = new[] { PhotoIdentificationMode }
            }
        };

        using var content = new StringContent(
            JsonSerializer.Serialize(payload, JsonOptions),
            Encoding.UTF8,
            "application/json");
        using var response = await client.PostAsync("Api/V1/Person/CreatePersonRange", content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "DataExtraction chart ensure HTTP {Status}. PhotoId: {PhotoId}, Body: {Body}",
                (int)response.StatusCode, record.Id, Truncate(body));
            return DataExtractionSyncResult.Fail("قرار گرفتن روی چارت ناموفق بود.");
        }

        var results = JsonSerializer.Deserialize<List<CommandResponseDto>>(body, JsonOptions);
        var first = results?.FirstOrDefault();
        if (first == null)
            return DataExtractionSyncResult.Fail("پاسخ چارت معتبر نبود.");

        if (first.Success || IsAlreadyOnFoodChart(first))
            return DataExtractionSyncResult.Ok(first.Message ?? "چارت تأیید شد.");

        return DataExtractionSyncResult.Fail(
            first.Errors?.FirstOrDefault() ?? first.Message ?? "قرار گرفتن روی چارت ناموفق بود.");
    }

    private static void EnsurePhotoIdentificationMode(JsonObject person)
    {
        var key = FindPropertyName(person, "identificationModes") ?? "identificationModes";
        var modes = person[key] as JsonArray ?? new JsonArray();
        var hasPhoto = modes.Any(IsPhotoIdentificationMode);
        if (!hasPhoto)
            modes.Add(PhotoIdentificationMode);
        person[key] = modes;
    }

    private static bool IsPhotoIdentificationMode(JsonNode? node)
    {
        if (node is not JsonValue value)
            return false;
        if (value.TryGetValue<int>(out var number))
            return number == PhotoIdentificationMode;
        if (value.TryGetValue<string>(out var text))
            return string.Equals(text, "Photo", StringComparison.OrdinalIgnoreCase)
                   || text == PhotoIdentificationMode.ToString();
        return false;
    }

    private static long ReadLong(JsonObject node, string name)
    {
        var key = FindPropertyName(node, name);
        if (key == null || node[key] is not JsonValue value)
            return 0;
        if (value.TryGetValue<long>(out var number))
            return number;
        if (value.TryGetValue<string>(out var text) && long.TryParse(text, out number))
            return number;
        return 0;
    }

    private static void SetProperty(JsonObject node, string name, JsonNode? value)
    {
        var key = FindPropertyName(node, name) ?? name;
        node[key] = value;
    }

    private static void RemoveProperty(JsonObject node, string name)
    {
        var key = FindPropertyName(node, name);
        if (key != null)
            node.Remove(key);
    }

    private static string? FindPropertyName(JsonObject node, string name)
        => node.Select(p => p.Key)
            .FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));

    private static bool IsAlreadyOnFoodChart(CommandResponseDto response)
    {
        var text = string.Join(" ",
            new[] { response.Message }.Concat(response.Errors ?? Enumerable.Empty<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x)));
        return text.Contains("قبلاً", StringComparison.Ordinal) &&
               text.Contains(FoodPersonnelChartName, StringComparison.Ordinal);
    }

    private static string Truncate(string? value)
        => string.IsNullOrEmpty(value) ? "" : value.Length <= 400 ? value : value[..400];

    private sealed class AuthResponseDto
    {
        public string? Token { get; set; }
        public bool IsAuthSuccessful { get; set; }
        public string? Message { get; set; }
    }

    private sealed class CommandResponseDto
    {
        public bool Success { get; set; }
        public string? Message { get; set; }
        public List<string>? Errors { get; set; }
    }
}

public sealed class DataExtractionSyncResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";

    public static DataExtractionSyncResult Ok(string message) => new() { Success = true, Message = message };
    public static DataExtractionSyncResult Fail(string message) => new() { Success = false, Message = message };
}
