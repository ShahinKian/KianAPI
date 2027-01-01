using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public enum MembershipOutcome { Applied, NotFound, LastOwner }

public sealed class TenantMembershipService(RadioDbContext db)
{
    public static CompanyUser NewMember(long userId, string role) => new()
    {
        PublicId = Guid.NewGuid(), UserId = userId,
        Username = "uid:" + userId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        TenantRole = role, JoinedAtDate = DateTimeOffset.UtcNow
    };

    public async Task<MembershipOutcome> ChangeAsync(Guid tenant, long userId, string? role, bool grant,
        CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var company = await db.Companies.SingleOrDefaultAsync(x => x.PublicId == tenant && x.IsActive && !x.IsDeleted, ct);
            if (company is null) return MembershipOutcome.NotFound;
            var member = await db.CompanyUsers.SingleOrDefaultAsync(x => x.CompanyId == company.Id && x.UserId == userId, ct);
            if (grant)
            {
                if (member is null)
                {
                    member = NewMember(userId, "Viewer");
                    member.CompanyId = company.Id;
                    db.CompanyUsers.Add(member);
                }
            }
            else
            {
                if (member is null) return MembershipOutcome.NotFound;
                if (string.Equals(member.TenantRole, "Owner", StringComparison.Ordinal) && !string.Equals(role, "Owner", StringComparison.Ordinal) &&
                    !await db.CompanyUsers.AnyAsync(x => x.CompanyId == company.Id && x.UserId != null &&
                        x.UserId != userId && x.TenantRole == "Owner", ct))
                    return MembershipOutcome.LastOwner;
                if (role is null) db.CompanyUsers.Remove(member);
                else member.TenantRole = role;
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return MembershipOutcome.Applied;
        });
    }
}
