using System.Text.Json;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class ContentWorkflowService
{
    public static bool CanTransition(string current, string target) => (current, target) switch
    {
        ("Draft", "InReview") => true,
        ("InReview", "Approved" or "Draft") => true,
        ("Approved", "Draft") => true,
        ("Draft" or "Approved" or "Published", "Archived") => true,
        ("Archived", "Draft") => true,
        _ => false
    };

    public static async Task RecordAsync(LibraryDbContext db, LibraryContent row, long actor,
        string action, string note, CancellationToken ct)
    {
        var tenant = row.TenantId;
        var content = row.Id;
        var categories = await db.CategoryLinks.AsNoTracking().Where(x => x.TenantId == tenant && x.ContentId == content)
            .Select(x => x.CategoryId).ToListAsync(ct);
        var credits = await db.Credits.AsNoTracking().Where(x => x.TenantId == tenant && x.ContentId == content)
            .Select(x => new { x.PersonId, x.Role }).ToListAsync(ct);
        var keywords = await db.Keywords.AsNoTracking().Where(x => x.TenantId == tenant && x.ContentId == content)
            .Select(x => x.Value).ToListAsync(ct);
        db.Revisions.Add(new ContentRevision { TenantId = tenant, ContentId = content, ActorId = actor,
            Action = action, Note = note, CreatedUtc = DateTimeOffset.UtcNow,
            SnapshotJson = JsonSerializer.Serialize(new { row.Title, row.Description, row.Kind, row.Structure,
                row.MediaKind, row.Language, row.DurationMilliseconds, row.Status, categories, credits, keywords }) });
    }
}
