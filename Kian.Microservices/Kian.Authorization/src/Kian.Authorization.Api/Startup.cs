using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Business;
using Kian.Authorization.DataAccess.Context;
using Kian.Core;
using Kian.Core.DataAccess.Context;
using Kian.Core.Extentions;

namespace Kian.Authorization.Api;

public static class Startup
{
    public static IServiceCollection AddStartupServices(this IServiceCollection services,
    IConfiguration configuration)
    {
        services.AddDefaultServices(configuration);
        services.AddConfigurationSqlDbContext<AuthDbContext>(configuration);
        services.AddBussinesStartup();
        services.AddCustomJwtBearer(configuration);
        services.AddCustomOptions(configuration);
        services.AddEndpoints(typeof(Program).Assembly);
        services.AddScoped<IApplicationDbInitializer, AuthDbInitializer>();

        return services;
    }
}
