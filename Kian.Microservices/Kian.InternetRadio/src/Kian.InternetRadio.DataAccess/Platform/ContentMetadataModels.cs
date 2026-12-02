namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class ContentCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? ParentId { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
}

public sealed class ContentCategoryLink
{
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public Guid CategoryId { get; set; }
}

public sealed class ContentPerson
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Biography { get; set; } = "";
}

public sealed class ContentCredit
{
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public Guid PersonId { get; set; }
    public string Role { get; set; } = "";
}

public sealed class ContentKeyword
{
    public Guid TenantId { get; set; }
    public Guid ContentId { get; set; }
    public string Value { get; set; } = "";
}
