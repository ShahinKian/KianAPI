using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation;
using FluentValidation.AspNetCore;
using Kian.Core.DataAccess.Context;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.Advertisements.Services;
using Kian.InternetRadio.Business.LiveSteamTags.Services;
using Kian.InternetRadio.Business.LiveStreams.Services;
using Kian.InternetRadio.Business.ProgramEpisodeFiles.Services;
using Kian.InternetRadio.Business.ProgramEpisodes.Services;
using Kian.InternetRadio.Business.ProgramInTags.Services;
using Kian.InternetRadio.Business.Programs.Services;
using Kian.InternetRadio.Business.ProgramSectionTypes.Services;
using Kian.InternetRadio.Business.ProgramTypes.Services;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.CompanySchedules.Services;
using Kian.InternetRadio.Business.SingleContents.Services;
using Kian.InternetRadio.Business.Tags.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Kian.InternetRadio.Business.VodCenters.Services;
using Kian.InternetRadio.Business.MediaFiles.Services;
using Kian.InternetRadio.Business.Episodes.Services;
using Kian.InternetRadio.Business.Seasons.Services;
using Kian.InternetRadio.Business.SeriesContents.Services;
using Mapster;
using MapsterMapper;

namespace Kian.InternetRadio.Business;

public static class BusinessStartup
{
    public static IServiceCollection AddBussinessStartup(
     this IServiceCollection services)
    {
        ///Add Enabling MediatR
        services.AddMediatR(config => config.RegisterServicesFromAssembly(typeof(BusinessStartup).Assembly));
        //// After: Enabling auto-validation only
        services.AddFluentValidationAutoValidation();
        //// After: Enabling client validation only:
        services.AddFluentValidationClientsideAdapters();
        services.AddValidatorsFromAssembly(typeof(BusinessStartup).Assembly);
        // Register all mapping configurations in one shared instance.
        var mappingConfig = new TypeAdapterConfig();
        mappingConfig.Scan(typeof(BusinessStartup).Assembly);
        services.AddSingleton(mappingConfig);
        services.AddScoped<IMapper, ServiceMapper>();

        //register custom services
        services.AddScoped<ICompanyService, CompanyService>();        
        services.AddScoped<IProgramService, ProgramService>();
        services.AddScoped<IProgramTypeService, ProgramTypeService>();
        services.AddScoped<IProgramSectionTypeService, ProgramSectionTypeService>();
        services.AddScoped<IProgramTagService, ProgramTagService>();
        services.AddScoped<IProgramEpisodeService, ProgramEpisodeService>();
        services.AddScoped<IProgramEpisodeFileService, ProgramEpisodeFileService>();
        services.AddScoped<ILiveStreamService, LiveStreamService>();
        services.AddScoped<ILiveStreamTagService, LiveStreamTagService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<ICompanyScheduleService, CompanyScheduleService>();
        services.AddScoped<IAdvertisementService, AdvertisementService>();
        services.AddScoped<ISingleContentService, SingleContentService>();
        services.AddScoped<ISeriesContentService, SeriesContentService>();
        services.AddScoped<IMediaFileService, MediaFileService>();
        services.AddScoped<IEpisodeService, EpisodeService>();
        services.AddScoped<ISeasonService, SeasonService>();
        services.AddScoped<IVodCenterService, VodCenterService>();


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
            options.AddPolicy(name: "VodCorsPolicy", builder
                => builder
                    .WithOrigins(
                        "http://localhost:3000",
                        "http://40seda.ir",
                        "https://40seda.ir")
                    .AllowAnyMethod()
                    .AllowAnyHeader()
                    .AllowCredentials());
        });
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
