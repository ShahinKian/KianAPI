using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Kian.Core.Extentions;

public sealed class SoftDeleteInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is null)
        {
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        IEnumerable<EntityEntry<ISoftDeleteEntity>> entities =
        eventData.Context.ChangeTracker.Entries<ISoftDeleteEntity>()
        .Where(e => e.State == EntityState.Deleted);

        foreach (EntityEntry<ISoftDeleteEntity> softDeleted in entities)
        {
            softDeleted.State = EntityState.Modified;
            softDeleted.Entity.IsDeleted = true;
            softDeleted.Entity.DeletedOnUtc = DateTimeOffset.UtcNow;
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}