using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Security.Claims;
using Kian.Core.Domain.Logger;
using Kian.Core.Extentions;

namespace Kian.Core.Domain.AuditableEntity;

public static class AuditableShadowProperties
{

    #region Private Methods
    public static readonly Func<object, string> EFPropertyCreatedByBrowserName =
     entity => EF.Property<string>(entity, CreatedByBrowserName);
    public static readonly string CreatedByBrowserName = nameof(CreatedByBrowserName);

    public static readonly Func<object, string> EFPropertyModifiedByBrowserName =
     entity => EF.Property<string>(entity, ModifiedByBrowserName);
    public static readonly string ModifiedByBrowserName = nameof(ModifiedByBrowserName);

    public static readonly Func<object, string> EFPropertyCreatedByIp =
     entity => EF.Property<string>(entity, CreatedByIp);
    public static readonly string CreatedByIp = nameof(CreatedByIp);

    public static readonly Func<object, string> EFPropertyModifiedByIp =
     entity => EF.Property<string>(entity, ModifiedByIp);
    public static readonly string ModifiedByIp = nameof(ModifiedByIp);

    public static readonly Func<object, int?> EFPropertyCreatedByUserId =
     entity => EF.Property<int?>(entity, CreatedByUserId);
    public static readonly string CreatedByUserId = nameof(CreatedByUserId);

    public static readonly Func<object, int?> EFPropertyModifiedByUserId =
     entity => EF.Property<int?>(entity, ModifiedByUserId);
    public static readonly string ModifiedByUserId = nameof(ModifiedByUserId);

    public static readonly Func<object, DateTime?> EFPropertyCreatedDateTime =
     entity => EF.Property<DateTime?>(entity, CreatedDateTime);
    public static readonly string CreatedDateTime = nameof(CreatedDateTime);

    public static readonly Func<object, DateTime?> EFPropertyModifiedDateTime =
     entity => EF.Property<DateTime?>(entity, ModifiedDateTime);
    public static readonly string ModifiedDateTime = nameof(ModifiedDateTime);



    #endregion

    #region Methods
    public static void AddAuditableShadowProperties(this ModelBuilder modelBuilder)
    {
        ArgumentException.ThrowIfNullOrEmpty(nameof(modelBuilder));

        foreach (var clrType in modelBuilder.Model
                       .GetEntityTypes()
                       .Where(e => typeof(IAuditableEntity)
                       .IsAssignableFrom(e.ClrType))
                       .Select(e => e.ClrType))
        {
            modelBuilder.Entity(clrType).Property<string>(CreatedByBrowserName).HasMaxLength(1000);
            modelBuilder.Entity(clrType).Property<string>(ModifiedByBrowserName).HasMaxLength(1000);

            modelBuilder.Entity(clrType).Property<string>(CreatedByIp).HasMaxLength(255);
            modelBuilder.Entity(clrType).Property<string>(ModifiedByIp).HasMaxLength(255);

            modelBuilder.Entity(clrType).Property<int?>(CreatedByUserId);
            modelBuilder.Entity(clrType).Property<int?>(ModifiedByUserId);

            modelBuilder.Entity(clrType).Property<DateTime?>(CreatedDateTime);
            modelBuilder.Entity(clrType).Property<DateTime?>(ModifiedDateTime);

        }

    }

    public static void SetAuditableEntityPropertyValues(
        this ChangeTracker changeTracker,
        AppShadowProperties props
    )
    {
        ArgumentNullException.ThrowIfNull(nameof(changeTracker));

        if (props is null)
        {
            return;
        }

        var modifiedEntries = changeTracker.Entries<IAuditableEntity>()
        .Where(x => x.State == EntityState.Modified);

        foreach (var modifiedEntry in modifiedEntries)
        {
            modifiedEntry.SetAddedShadowProperties(props);
        }
    }

    public static void SetAddedShadowProperties(this EntityEntry<IAuditableEntity> addedEntry,
    AppShadowProperties props)
    {
        if (addedEntry == null)
        {
            throw new ArgumentNullException(nameof(addedEntry));
        }

        if (props == null)
        {
            return;
        }

        addedEntry.Property(CreatedDateTime).CurrentValue = props.Now;
        if (!string.IsNullOrWhiteSpace(props.UserAgent))
        {
            addedEntry.Property(CreatedByBrowserName).CurrentValue = props.UserAgent;
        }

        if (!string.IsNullOrWhiteSpace(props.UserIp))
        {
            addedEntry.Property(CreatedByIp).CurrentValue = props.UserIp;
        }

        if (props.UserId.HasValue)
        {
            addedEntry.Property(CreatedByUserId).CurrentValue = props.UserId;
        }
    }

    public static void SetAddedShadowProperties(this EntityEntry<AppLogItem> addedEntry, AppShadowProperties props)
    {
        if (addedEntry == null)
        {
            throw new ArgumentNullException(nameof(addedEntry));
        }

        if (props == null)
        {
            return;
        }

        addedEntry.Property(CreatedDateTime).CurrentValue = props.Now;
        if (!string.IsNullOrWhiteSpace(props.UserAgent))
        {
            addedEntry.Property(CreatedByBrowserName).CurrentValue = props.UserAgent;
        }

        if (!string.IsNullOrWhiteSpace(props.UserIp))
        {
            addedEntry.Property(CreatedByIp).CurrentValue = props.UserIp;
        }

        if (props.UserId.HasValue)
        {
            addedEntry.Property(CreatedByUserId).CurrentValue = props.UserId;
        }
    }

    public static void SetModifiedShadowProperties(this EntityEntry<IAuditableEntity> modifiedEntry,
        AppShadowProperties props)
    {
        if (modifiedEntry == null)
        {
            throw new ArgumentNullException(nameof(modifiedEntry));
        }

        if (props == null)
        {
            return;
        }

        modifiedEntry.Property(ModifiedDateTime).CurrentValue = props.Now;
        if (!string.IsNullOrWhiteSpace(props.UserAgent))
        {
            modifiedEntry.Property(ModifiedByBrowserName).CurrentValue = props.UserAgent;
        }

        if (!string.IsNullOrWhiteSpace(props.UserIp))
        {
            modifiedEntry.Property(ModifiedByIp).CurrentValue = props.UserIp;
        }

        if (props.UserId.HasValue)
        {
            modifiedEntry.Property(ModifiedByUserId).CurrentValue = props.UserId;
        }
    }

    public static AppShadowProperties GetShadowProperties(this IHttpContextAccessor httpContextAccessor)
    {
        if (httpContextAccessor == null)
        {
            return null;
        }

        var httpContext = httpContextAccessor.HttpContext;
        return new AppShadowProperties
        {
            UserAgent = httpContext?.Request?.Headers["User-Agent"].ToString(),
            UserIp = httpContext?.Connection?.RemoteIpAddress?.ToString(),
            Now = DateTime.UtcNow,
            UserId = GetUserId(httpContext)
        };
    }

    private static int? GetUserId(HttpContext httpContext)
    {
        int? userId = null;
        var userIdValue = httpContext?.User.Identity.GetUserId();
        if (!string.IsNullOrWhiteSpace(userIdValue))
        {
            userId = int.Parse(userIdValue, NumberStyles.Number, CultureInfo.InvariantCulture);
        }

        return userId;
    }
    #endregion

}
