using Kian.Core.Extentions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kian.Core.DataAccess.Context;

public class DbContextFactory<TContext> : IDesignTimeDbContextFactory<TContext>
   where TContext : ProjectDbContext
{
    private readonly IConfiguration _configuration;

    public DbContextFactory()
    {
        // بارگذاری تنظیمات از appsettings.json
        var builder = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);

        _configuration = builder.Build();
    }
    public TContext CreateDbContext(string[] args)
    {
        var services=new ServiceCollection();
        services.AddOptions();
        services.AddLogging(cfg=>cfg.AddConsole().AddDebug());
        services.AddSingleton<IHttpContextAccessor,HttpContextAccessor>();
        services.AddSingleton<ILoggerFactory,LoggerFactory>();
        services.AddSingleton<AuditableEntitiesInterceptor>();
 
        var serviceProvider=services.BuildServiceProvider();
        var optionsBuilder = new DbContextOptionsBuilder<TContext>();
        var connectionString = _configuration.GetConnectionString("DefaultConnection");
        optionsBuilder.UseConfiguredMsSql<TContext>(serviceProvider,connectionString);

        return (TContext)Activator.CreateInstance(typeof(TContext), optionsBuilder.Options);
    }



}
