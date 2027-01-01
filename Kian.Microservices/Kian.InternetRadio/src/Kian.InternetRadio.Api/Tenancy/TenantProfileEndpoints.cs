using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public static class TenantProfileEndpoints
{
    public static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/v1/tenants/{tenant:guid}/profile")
            .RequireAuthorization().RequireRateLimiting("tenant-api");
        group.MapGet("/", Read);
        group.MapPut("/", Save);
        TenantLocalizationEndpoints.Map(app);
    }

    public sealed record ProfileRequest(string CustomerType, string LegalName, string RegistrationNumber,
        string ContactEmail, string ContactPhone, string BillingAddress, string TimeZoneId, string Locale,
        byte[]? RowVersion);

    private static Task<bool> Allowed(TenantAccess access, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        access.Companies(user, true).AnyAsync(x => x.PublicId == tenant, ct);

    private static async Task<IResult> Read(Guid tenant, TenantProfileDbContext db, TenantAccess access,
        ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(access, user, tenant, ct)) return Results.NotFound();
        var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant, ct);
        return profile is null ? Results.NotFound() : Results.Ok(profile);
    }

    private static bool Valid(ProfileRequest input)
    {
        if (input.CustomerType is not ("Individual" or "Organization") ||
            string.IsNullOrWhiteSpace(input.LegalName) || input.LegalName.Length > 200 ||
            input.RegistrationNumber is null || input.RegistrationNumber.Length > 100 ||
            (string.Equals(input.CustomerType, "Organization", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(input.RegistrationNumber)) ||
            input.ContactEmail is null || input.ContactEmail.Length > 254 ||
            !MailAddress.TryCreate(input.ContactEmail, out var address) || !string.Equals(address.Address, input.ContactEmail, StringComparison.Ordinal) ||
            input.ContactPhone is null || input.ContactPhone.Length > 50 ||
            input.BillingAddress is null || input.BillingAddress.Length > 1000 ||
            string.IsNullOrWhiteSpace(input.TimeZoneId) || input.TimeZoneId.Length > 100 ||
            string.IsNullOrWhiteSpace(input.Locale) || input.Locale.Length > 20) return false;
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(input.TimeZoneId);
            _ = CultureInfo.GetCultureInfo(input.Locale);
            return true;
        }
        catch (TimeZoneNotFoundException) { return false; }
        catch (InvalidTimeZoneException) { return false; }
        catch (CultureNotFoundException) { return false; }
    }

    private static async Task<IResult> Save(Guid tenant, ProfileRequest input, TenantProfileDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(access, user, tenant, ct)) return Results.NotFound();
        if (!Valid(input) || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var uid))
            return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var row = await db.Profiles.SingleOrDefaultAsync(x => x.TenantId == tenant, ct);
        if (row is null)
        {
            if (input.RowVersion is not null) return Results.Conflict();
            row = new TenantProfile { TenantId = tenant };
            db.Profiles.Add(row);
        }
        else if (input.RowVersion is null || !row.RowVersion.SequenceEqual(input.RowVersion))
            return Results.Conflict("Profile has changed.");
        row.CustomerType = input.CustomerType;
        row.LegalName = input.LegalName.Trim();
        row.RegistrationNumber = input.RegistrationNumber.Trim();
        row.ContactEmail = input.ContactEmail;
        row.ContactPhone = input.ContactPhone.Trim();
        row.BillingAddress = input.BillingAddress.Trim();
        row.TimeZoneId = input.TimeZoneId;
        row.Locale = input.Locale;
        row.UpdatedBy = uid;
        row.UpdatedUtc = DateTimeOffset.UtcNow;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        return Results.Ok(new { row.RowVersion, row.UpdatedUtc });
    }
}
