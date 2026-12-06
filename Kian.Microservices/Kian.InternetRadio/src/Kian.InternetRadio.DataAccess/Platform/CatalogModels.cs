namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class Brand
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public bool Active { get; set; } = true;
}

public sealed class BrandCenter
{
    public Guid TenantId { get; set; }
    public Guid BrandId { get; set; }
    public Guid CenterId { get; set; }
}

public sealed class LibraryContent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Structure { get; set; } = "";
    public string MediaKind { get; set; } = "";
    public string Language { get; set; } = "fa";
    public string Status { get; set; } = "Draft";
    public bool ClassroomPrivate { get; set; }
    public long? DurationMilliseconds { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class LibraryPublication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public Guid CenterId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset? EndUtc { get; set; }
    public bool Enabled { get; set; }
}

public sealed class LibraryRelation
{
    public Guid TenantId { get; set; }
    public Guid ParentId { get; set; }
    public Guid ChildId { get; set; }
    public int Position { get; set; }
}
