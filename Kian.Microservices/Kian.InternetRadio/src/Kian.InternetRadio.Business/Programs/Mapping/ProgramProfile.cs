using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.Programs.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Programs.Mapping;

public class ProgramProfile : Profile
{
    public ProgramProfile()
    {
        CreateMap<AddProgramViewModel, Program>()
        .ForMember(x => x.Duration, m => m.MapFrom(s => TimeSpan.FromMinutes(s.Duration)))
        .ForMember(x => x.ProgramTypeId, m => m.Ignore());

        CreateMap<EditProgramViewModel, Program>()
        .ForMember(x=>x.Duration,m=>m.MapFrom(s=>TimeSpan.FromMinutes(s.Duration)));

        CreateMap<Program, ProgramViewModel>()
        .ForMember(x => x.Duration, m => m.MapFrom(s => s.Duration.TotalMinutes))
        .ForMember(x => x.RadioName, m => m.MapFrom(s => s.Company.Name))
        .ForMember(x => x.RadioId, m => m.MapFrom(s => s.Company.PublicId))
        .ForMember(x=>x.ProgramTypeId,m=>m.MapFrom(s=>s.ProgramType.PublicId))
        .ForMember(x=>x.ProgramTypeName,m=>m.MapFrom(s=>s.ProgramType.Name));
        CreateMap<Program,SelectListItemModel>()
        .ForMember(x=>x.Value,m=>m.MapFrom(s=>s.PublicId))
        .ForMember(x=>x.Label,m=>m.MapFrom(s=>s.Title));
    }

}
