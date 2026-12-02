namespace Kian.InternetRadio.DataAccess.Platform;

public sealed class TenantPortal
{
    public Guid TenantId { get; set; }
    public string Title { get; set; } = "";
    public string LogoKey { get; set; } = "";
    public string ThemeJson { get; set; } = "{}";
    public string SeoDescription { get; set; } = "";
    public byte[] RowVersion { get; set; } = [];
}

public sealed class PortalDomain
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Host { get; set; } = "";
    public bool Verified { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
}

public sealed class PortalPage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string LayoutJson { get; set; } = "[]";
    public bool Published { get; set; }
}
