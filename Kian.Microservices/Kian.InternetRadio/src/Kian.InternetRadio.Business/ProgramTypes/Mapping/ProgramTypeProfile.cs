using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using DNTPersianUtils.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.ProgramTypes.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramTypes.Mapping;

public class ProgramTypeProfile : Profile
{
    public ProgramTypeProfile()
    {
        CreateMap<AddProgramTypeViewModel,ProgramType>();
        CreateMap<ProgramType, ProgramTypeViewModel>()
        .ForMember(x=>x.DeletedOnUtc,m=>m.MapFrom(s=>
        s.DeletedOnUtc.ToShortPersianDateTimeString(DateTimeOffsetPart.IranLocalDateTime)));
        CreateMap<EditProgramTypeViewModel,ProgramType>();
        CreateMap<ProgramType,SelectListItemModel>()
        .ForMember(x=>x.Value,m=>m.MapFrom(s=>s.PublicId))
        .ForMember(x=>x.Label,m=>m.MapFrom(s=>s.Name));
    }
}
