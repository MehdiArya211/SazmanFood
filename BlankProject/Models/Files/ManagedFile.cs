namespace Food.Models.Files;

public sealed record ManagedFile(Guid Id, string Name, long Size, DateTime CreatedUtc, long UploadedBy,
    string UploadedByName, string Category, string ContentType);

public sealed class FileManagerPage
{
    public IReadOnlyList<ManagedFile> Files { get; init; } = [];
    public string Search { get; init; } = "";
    public string Category { get; init; } = "all";
    public int Page { get; init; }
    public int Pages { get; init; }
    public int Matches { get; init; }
    public int Total { get; init; }
    public long TotalBytes { get; init; }
    public IReadOnlyDictionary<string, int> Counts { get; init; } = new Dictionary<string, int>();
}
