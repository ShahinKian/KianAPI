using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace Kian.Core.Extentions;

public static class WebApplicationExtentions
{
    public static WebApplication AddConfigureApplication(this WebApplication app)
    {

        ArgumentNullException.ThrowIfNull(nameof(app));

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi("/openapi/v1.json");
            app.UseHsts();
        }
        app.UseStaticFiles();



        app.UseExceptionHandler(o => { });
        app.UseStatusCodePages();
        return app;
    }

}
