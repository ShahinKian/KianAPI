using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.Core.DataAccess.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kian.Core.Extentions;

public static class MsSqlServiceCollectionExtentions
{
    public static IServiceCollection AddConfigurationSqlDbContext<TContext>(
      this IServiceCollection services,
      IConfiguration config)
      where TContext : ProjectDbContext
    {
        var connectionString=config.GetConnectionString("DefaultConnection");
        services.AddSingleton<ILoggerFactory, LoggerFactory>();
        services.AddScoped<IUnitOfWork>(serviceProvider =>
        {
            var context = serviceProvider.GetRequiredService<TContext>();
            SetCascadeOnSaveChanges(context);
            return context;
        });

        services.AddDbContextPool<TContext>((serviceProvider,optionBuilder) =>
        optionBuilder.UseConfiguredMsSql<TContext>(serviceProvider,connectionString));

        return services;
    }

    public static void UseConfiguredMsSql<TContext>(
        this DbContextOptionsBuilder optionsBuilder,
        IServiceProvider serviceProvider,
        string connectionString)
        where TContext : ProjectDbContext
    {
        ArgumentNullException.ThrowIfNull(nameof(optionsBuilder));

        optionsBuilder.UseSqlServer(
            connectionString,
            sqlServerOptionsBuilder =>
            {
                sqlServerOptionsBuilder.CommandTimeout((int)TimeSpan.FromMinutes(3).TotalSeconds);
                sqlServerOptionsBuilder.EnableRetryOnFailure(10,
                TimeSpan.FromSeconds(7),
                null);
                sqlServerOptionsBuilder.MigrationsAssembly(typeof(TContext).Assembly.FullName);
            }
        );

    optionsBuilder.AddInterceptors(
      new SoftDeleteInterceptor(),
      new PersianYeKeCommandInterceptor(),
      serviceProvider.GetRequiredService<AuditableEntitiesInterceptor>());

      optionsBuilder.ConfigureWarnings(warning=>
      {
        warning.Log(
            (CoreEventId.LazyLoadOnDisposedContextWarning,LogLevel.Warning),
            (CoreEventId.DetachedLazyLoadingWarning,LogLevel.Warning),
            (CoreEventId.ManyServiceProvidersCreatedWarning,LogLevel.Warning),
            (CoreEventId.SensitiveDataLoggingEnabledWarning,LogLevel.Information)
        );
      });

      optionsBuilder.EnableSensitiveDataLogging().EnableDetailedErrors();
    }

    private static void SetCascadeOnSaveChanges<TContext>(TContext context)
    where TContext : DbContext
    {
        context.ChangeTracker.CascadeDeleteTiming = CascadeTiming.OnSaveChanges;
        context.ChangeTracker.DeleteOrphansTiming = CascadeTiming.OnSaveChanges;
    }
}
