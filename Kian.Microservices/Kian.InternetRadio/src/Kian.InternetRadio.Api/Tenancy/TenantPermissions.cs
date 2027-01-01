using System.Security.Claims;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public static class TenantPermissions
{
    public const string ContentRightsManage = "content.rights.manage";
    public const string ContentEdit = "content.edit";
    public const string ContentMetadata = "content.metadata";
    public const string ContentReview = "content.review";
    public const string ContentCreate = "content.create";
    public const string ContentPublish = "content.publish";
    public const string MediaUpload = "media.upload";
    public const string BroadcastEdit = "broadcast.edit";
    public const string BroadcastApprove = "broadcast.approve";
    public const string BroadcastPublish = "broadcast.publish";

    private static readonly HashSet<string> Catalog = new(StringComparer.Ordinal)
    {
        ContentRightsManage, ContentEdit, ContentMetadata, ContentReview, ContentCreate, ContentPublish, MediaUpload, BroadcastEdit, BroadcastApprove, BroadcastPublish
    };

    public static bool IsKnown(string? permission) => permission is not null && Catalog.Contains(permission);
    public static string[] All() => Catalog.OrderBy(x => x, StringComparer.Ordinal).ToArray();
}
