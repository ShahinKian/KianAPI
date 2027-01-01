using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using MapsterMapper;
using FluentValidation;
using FluentValidation.AspNetCore;
using Kian.Authorization.Business.Services;
using Kian.Core.DataAccess.Context;
using Kian.Core.Domain.Dtos;
using Kian.Core.Extentions;
using Kian.Core.Services.Token;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace Kian.Authorization.Business;

public static class BusinessStartup
{
    public static IServiceCollection AddBussinesStartup(
     this IServiceCollection services)
    {
        ///Add Enabling MediatR
        services.AddMediatR(config => config.RegisterServicesFromAssembly(typeof(BusinessStartup).Assembly));
        //// After: Enabling auto-validation only
        services.AddFluentValidationAutoValidation();
        //// After: Enabling client validation only:
        services.AddFluentValidationClientsideAdapters();
        services.AddValidatorsFromAssembly(typeof(BusinessStartup).Assembly);
        // Register mapping configuration for this service.
        var mappingConfig = new TypeAdapterConfig();
        mappingConfig.Scan(typeof(BusinessStartup).Assembly);
        services.AddSingleton(mappingConfig);
        services.AddScoped<IMapper, ServiceMapper>();

        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<ITokenStoreService, TokenStoreService>();
        services.AddScoped<ITokenValidatorService, Services.TokenValidatorService>();

        services.AddCustomAntiforgery();
        services.AddCustomCors();

        return services;
    }
    public static void AddCustomAntiforgery(this IServiceCollection services)
    {
        services.AddAntiforgery(x => x.HeaderName = "X-XSRF-TOKEN");
        services.AddMvc(options => { options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()); });
    }
    public static void AddCustomCors(this IServiceCollection services)
        => services.AddCors(options =>
        {
            options.AddPolicy(name: "CorsPolicy", builder
                => builder
                    .WithOrigins(
                        "http://localhost:3000") //Note:  The URL must be specified without a trailing slash (/).
                    .AllowAnyMethod()
                    .AllowAnyHeader()
                    
                    .AllowCredentials());
        });
    public static void AddCustomJwtBearer(this IServiceCollection services, IConfiguration configuration)
    {
        var bearerTokenOption = configuration.GetSection("BearerTokens").Get<BearerTokensOptions>()
            ?? throw new InvalidOperationException("BearerTokens configuration is required.");
        JwtAuthority.RequireOrigin(bearerTokenOption.Issuer);
        if (string.IsNullOrWhiteSpace(bearerTokenOption.Audience))
            throw new InvalidOperationException("Configure BearerTokens:Audience.");
        var signingKeys = JwtSigningKeys.Load(bearerTokenOption);
        services.AddSingleton(signingKeys);
        services.AddScoped<ITokenFactoryService, TokenFactoryService>();

        // Only needed for custom roles.
        services.AddAuthorization(options =>
        {
            options.AddPolicy(CustomRoles.Admin, policy => policy.RequireRole(CustomRoles.Admin));
            options.AddPolicy(CustomRoles.User, policy => policy.RequireRole(CustomRoles.User));
            options.AddPolicy(CustomRoles.Editor, policy => policy.RequireRole(CustomRoles.Editor));
        });

        // Needed for jwt auth.
        services.AddAuthentication(options =>
            {
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultSignInScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(cfg =>
            {
                cfg.RequireHttpsMetadata = true;
                cfg.SaveToken = false;
                cfg.TokenValidationParameters = new TokenValidationParameters
                {
                    // site that makes the token
                    ValidIssuer = bearerTokenOption.Issuer,
                    ValidateIssuer = true,

                    // site that consumes the token
                    ValidAudience = bearerTokenOption.Audience,
                    ValidateAudience = true,
                    IssuerSigningKeys = signingKeys.ValidationKeys,

                    // verify signature to avoid tampering
                    ValidateIssuerSigningKey = true,
                    TryAllIssuerSigningKeys = false,
                    ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
                    RequireExpirationTime = true,
                    ValidateLifetime = true, // validate the expiration
                    // tolerance for the expiration date
                    ClockSkew = TimeSpan.Zero
                };

                cfg.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context =>
                    {
                        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                            .CreateLogger(nameof(JwtBearerEvents));

                        logger.LogWarning("Authentication failed: {ExceptionType}", context.Exception.GetType().Name);

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = context =>
                    {
                        var tokenValidatorService =
                            context.HttpContext.RequestServices.GetRequiredService<ITokenValidatorService>();

                        if (context.Principal?.FindFirst("token_use")?.Value != "access")
                        {
                            context.Fail("Invalid token type.");
                            return Task.CompletedTask;
                        }
                        return tokenValidatorService.ValidateAsync(context);
                    },
                    OnMessageReceived = context => { return Task.CompletedTask; },
                    OnChallenge = context =>
                    {
                        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                            .CreateLogger(nameof(JwtBearerEvents));

                        logger.LogDebug("Authentication challenge issued.");

                        return Task.CompletedTask;
                    }
                };
            });
    }

    public static void AddCustomOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<BearerTokensOptions>()
            .Bind(configuration.GetSection(key: "BearerTokens"))
            .Validate(
                bearerTokens =>
                {
                    return bearerTokens.AccessTokenExpirationMinutes < bearerTokens.RefreshTokenExpirationMinutes;
                },
                failureMessage:
                "RefreshTokenExpirationMinutes is less than AccessTokenExpirationMinutes. Obtaining new tokens using the refresh token should happen only if the access token has expired.");

    }
    /// <summary>
    ///     Creates and seeds the database.
    /// </summary>
    public static void InitializeDb(this IServiceProvider serviceProvider)
    {
        serviceProvider.RunScopedService<IApplicationDbInitializer>(dbInitialize =>
        {
            dbInitialize.Initialize();
            dbInitialize.SeedData();
        });
    }
}

