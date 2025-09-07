using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Logger;
using Microsoft.EntityFrameworkCore;

namespace Kian.Core.DataAccess.Context;

public class ProjectDbContext(DbContextOptions options)
 : DbContext(options), IUnitOfWork, IProjectContext
{

    #region OnModelCreating

    #endregion
    #region IUnitOfWork
    public void AddRange<TEntity>(IEnumerable<TEntity> entities) where TEntity : class
       => Set<TEntity>().AddRange(entities);
    
    public async Task AddRangeAsync<TEntity>(IEnumerable<TEntity> entities) where TEntity : class
      => await Set<TEntity>().AddRangeAsync(entities);
    
    public void ExecuteSqlInterpolatedCommand(FormattableString query)
       => Database.ExecuteSqlInterpolated(query);

    public void ExecuteSqlRawCommand(string query, params object[] parameters)
       => Database.ExecuteSqlRaw(query, parameters);

    public async Task ExecuteTransactionAsync(Func<Task> action)
    {
        var strategy = Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await Database.BeginTransactionAsync();
            await action();
            await transaction.CommitAsync();
        });
    }

    public T GetShadowPropertyValue<T>(object entity, string propertyName) where T
    : IConvertible
    {
        var value = Entry(entity).Property(propertyName).CurrentValue;
        return value != null ? (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture) : default;
    }

    public object GetShadowPropertyValue(object entity, string propertyName)
    => Entry(entity).Property(propertyName).CurrentValue;

    public void MarkAsChanged<TEntity>(TEntity entity) where TEntity : class
     => Update(entity);

    public void RemoveRange<TEntity>(IEnumerable<TEntity> entities) where TEntity : class
     => Set<TEntity>().RemoveRange(entities);


    #endregion
    #region Base Entities
    public virtual DbSet<AppLogItem> AppLogItems { get; set; }
    public virtual DbSet<AppSqlCache> AppSqlCache { get; set; }
    public virtual DbSet<AppDataProtectionKey> AppDataProtectionKeys { get; set; }
    #endregion
}
