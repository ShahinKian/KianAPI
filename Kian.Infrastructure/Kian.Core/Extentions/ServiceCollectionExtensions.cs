using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Asp.Versioning;
using FluentValidation;
using FluentValidation.AspNetCore;
using Kian.Core.Behaviors;
using Kian.Core.DataAccess.Context;
using Kian.Core.Exceptions;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.Core.Services.Security;
using Kian.Core.Services.Token;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Models;

namespace Kian.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDefaultServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOpenApi();
        services.AddProblemDetails(o =>
        {
            o.CustomizeProblemDetails = context =>
            {
                context.ProblemDetails.Instance = $"{context.HttpContext.Request.Method}{context.HttpContext.Request.Path}";
                context.ProblemDetails.Extensions.Add("requestId", context.HttpContext.TraceIdentifier);
                if (!context.ProblemDetails.Extensions.ContainsKey("traceId"))
                {
                    Activity activity = context.HttpContext.Features.Get<IHttpActivityFeature>()?.Activity;
                    if (activity != null)
                    {
                        context.ProblemDetails.Extensions.Add("traceId", activity.Id);
                    }
                }
            };
        });
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(UnitOfWorkBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));

        services.AddAllInterceptors();

        //Add Api Versioning Service
        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1);
            options.ApiVersionReader = new UrlSegmentApiVersionReader();
        })
        .AddApiExplorer(options =>
        {
            options.GroupNameFormat = "'v'V";
            options.SubstituteApiVersionInUrl = true;
        });
        services.AddSingleton<SoftDeleteInterceptor>();
        services.AddScoped<IFileUpladService, FileUpladService>();
        services.AddScoped<IAntiForgeryCookieService, AntiForgeryCookieService>();
        services.AddSingleton<ISecurityService, SecurityService>();
        services.AddScoped<IDeviceDetectionService, DeviceDetectionService>();
        services.AddScoped<ITokenFactoryService, TokenFactoryService>();
        return services;
    }
    private static IServiceCollection AddAllInterceptors(this IServiceCollection services)
    {
        services.AddSingleton<SoftDeleteInterceptor>();
        services.AddSingleton<PersianYeKeCommandInterceptor>();
        services.AddSingleton<AuditableEntitiesInterceptor>();

        return services;
    }
}
