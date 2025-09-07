using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess.Context;
using Kian.Core.Extentions;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kian.InternetRadio.DataAccess.Context;

public class RadioDbInitializer : IApplicationDbInitializer
{

    private readonly IServiceScopeFactory _scopeFactory;

    public RadioDbInitializer(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
        ArgumentNullException.ThrowIfNull(nameof(scopeFactory));
    }
    public void Initialize()
    {
        _scopeFactory.RunScopedService<RadioDbContext>(context =>
        {
            context.Database.Migrate();
        });

    }

    public void SeedData()
    {
        _scopeFactory.RunScopedService<RadioDbContext>(context =>
        {

            //ProgramType
            var programTypes = new List<ProgramType>();
            programTypes.Add(new ProgramType { Name = "اخبار",PublicId=Guid.NewGuid() });
            programTypes.Add(new ProgramType { Name = "ورزشی",PublicId=Guid.NewGuid() });
            programTypes.Add(new ProgramType { Name = "موسیقی",PublicId=Guid.NewGuid() });
            programTypes.Add(new ProgramType { Name = "مستند",PublicId=Guid.NewGuid() });
            if (!context.ProgramTypes.Any())
            {
                context.ProgramTypes.AddRange(programTypes);
                context.SaveChanges();
            }

            //ProgramType
            var programSectionTypes = new List<ProgramSectionType>();
            programSectionTypes.Add(new ProgramSectionType { Name = "تک قسمتی",PublicId=Guid.NewGuid() });
            programSectionTypes.Add(new ProgramSectionType { Name = "ویژه برنامه",PublicId=Guid.NewGuid() });
            programSectionTypes.Add(new ProgramSectionType { Name = "چند قسمتی",PublicId=Guid.NewGuid() });
            if (!context.ProgramSectionTypes.Any())
            {
                context.ProgramSectionTypes.AddRange(programSectionTypes);
                context.SaveChanges();
            }

        });

    }
}
