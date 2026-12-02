using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.Programs.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Programs.Mapping;

public class ProgramProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddProgramViewModel, Program>()
        .Map(x => x.Duration, s => TimeSpan.FromMinutes(s.Duration))
        .Ignore(x => x.ProgramTypeId);

        config.NewConfig<EditProgramViewModel, Program>()
        .Map(x=>x.Duration, s=>TimeSpan.FromMinutes(s.Duration));

        config.NewConfig<Program, ProgramViewModel>()
        .Map(x => x.Duration, s => s.Duration.TotalMinutes)
        .Map(x => x.RadioName, s => s.Company.Name)
        .Map(x => x.RadioId, s => s.Company.PublicId)
        .Map(x=>x.ProgramTypeId, s=>s.ProgramType.PublicId)
        .Map(x=>x.ProgramTypeName, s=>s.ProgramType.Name);
        config.NewConfig<Program,SelectListItemModel>()
        .Map(x=>x.Value, s=>s.PublicId)
        .Map(x=>x.Label, s=>s.Title);
    }

}
