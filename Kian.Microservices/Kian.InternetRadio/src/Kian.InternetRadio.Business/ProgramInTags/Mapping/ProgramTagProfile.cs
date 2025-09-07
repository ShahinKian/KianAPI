using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.ProgramInTags.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramInTags.Mapping;

public class ProgramTagProfile : Profile
{
    public ProgramTagProfile()
    {
      CreateMap<AddProgramTagViewModel,ProgramInTag>();
      CreateMap<ProgramInTag,ProgramTagViewModel>()
      .ForMember(x=>x.TagName,m=>m.MapFrom(s=>s.Tag.Name))
      .ForMember(x=>x.TagId,m=>m.MapFrom(s=>s.Tag.Id));
    }
}
