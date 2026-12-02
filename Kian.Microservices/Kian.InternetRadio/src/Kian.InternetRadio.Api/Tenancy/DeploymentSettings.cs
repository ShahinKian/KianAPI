namespace Kian.InternetRadio.Api.Tenancy;

public sealed record DeploymentSettings(string Mode, Guid? TenantId)
{
    public static DeploymentSettings Read(IConfiguration configuration)
    {
        var mode = configuration["Deployment:Mode"] ?? "Shared";
        if (string.Equals(mode, "Shared", StringComparison.OrdinalIgnoreCase))
            return new("Shared", null);
        if (string.Equals(mode, "Dedicated", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(configuration["Deployment:TenantId"], out var tenantId) && tenantId != Guid.Empty)
            return new("Dedicated", tenantId);
        throw new InvalidOperationException("Deployment must be Shared or Dedicated with a nonempty TenantId.");
    }
}
