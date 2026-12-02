using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.DataAccess.Context;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business;
using Kian.InternetRadio.DataAccess.Context;

namespace Kian.InternetRadio.Api;

public static class Startup
{
    public static IServiceCollection AddStartupServices(this IServiceCollection services,
    IConfiguration configuration)
    {
        services.AddDefaultServices(configuration);
        services.AddConfigurationSqlDbContext<RadioDbContext>(configuration);
        services.AddBussinessStartup();
        services.AddEndpoints(typeof(Program).Assembly);
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        services.AddCors(options => options.AddPolicy("VodCorsPolicy", policy =>
            policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));
        services.AddScoped<IApplicationDbInitializer, RadioDbInitializer>();
        return services;
    }
}
