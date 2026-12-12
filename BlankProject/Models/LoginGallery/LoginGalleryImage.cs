namespace Food.Models.LoginGallery;

public sealed class LoginGalleryImage
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedUtc { get; set; }
}

public sealed class LoginGalleryForm
{
    public Guid? Id { get; set; }
    public string Title { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public IFormFile? Image { get; set; }
}
