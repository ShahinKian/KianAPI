using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramSectionTypes.Mapping;

public class ProgramSectionTypeProfile:Profile
{
   public ProgramSectionTypeProfile()
   {
      CreateMap<ProgramSectionType,SelectListItemModel>()
      .ForMember(x=>x.Value,m=>m.MapFrom(s=>s.PublicId))
      .ForMember(x=>x.Label,m=>m.MapFrom(s=>s.Name));
   }
}
