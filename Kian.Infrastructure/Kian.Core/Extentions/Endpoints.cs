using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Kian.Core.Services.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kian.Core.Extentions;

public static class Endpoints
{

    public static IServiceCollection AddEndpoints(
        this IServiceCollection services,
        Assembly assembly)
    {
        ServiceDescriptor[] serviceDescriptors = assembly
            .DefinedTypes
            .Where(type => type is { IsAbstract: false, IsInterface: false } &&
                type.IsAssignableTo(typeof(IEndpointDefinition)))
            .Select(type => ServiceDescriptor.Transient(typeof(IEndpointDefinition), type))
            .ToArray();
        services.TryAddEnumerable(serviceDescriptors);

        return services;
    }

    public static void RegisterEndpointDefinitions(
        this RouteGroupBuilder group, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(nameof(group));
        
         // ایجاد مجموعه نسخه‌های API
        ApiVersionSet apiVersionSet = group.NewApiVersionSet()
        .HasApiVersion(new ApiVersion(1))
        .ReportApiVersions()
        .Build();

        // ایجاد گروه روت با نسخه‌بندی
         group.WithApiVersionSet(apiVersionSet);

        IEnumerable<IEndpointDefinition> endpointDefinitions = assembly
            .GetTypes()
            .Where(t => t.IsAssignableTo(typeof(IEndpointDefinition))
               && !t.IsAbstract && !t.IsInterface)
            .Select(Activator.CreateInstance)
            .Cast<IEndpointDefinition>();
        

        foreach (var endpointDef in endpointDefinitions)
        {
            endpointDef.RegisterEndpoints(group);
        }
    }

}
