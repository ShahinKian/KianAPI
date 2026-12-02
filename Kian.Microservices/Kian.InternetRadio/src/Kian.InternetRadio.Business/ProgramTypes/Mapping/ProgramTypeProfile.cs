using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using DNTPersianUtils.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.ProgramTypes.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramTypes.Mapping;

public class ProgramTypeProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddProgramTypeViewModel,ProgramType>();
        config.NewConfig<ProgramType, ProgramTypeViewModel>()
        .Map(x=>x.DeletedOnUtc, s=>
        s.DeletedOnUtc.ToShortPersianDateTimeString(DateTimeOffsetPart.IranLocalDateTime));
        config.NewConfig<EditProgramTypeViewModel,ProgramType>();
        config.NewConfig<ProgramType,SelectListItemModel>()
        .Map(x=>x.Value, s=>s.PublicId)
        .Map(x=>x.Label, s=>s.Name);
    }
}
