using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramSectionTypes.Mapping;

public class ProgramSectionTypeProfile : IRegister
{
   public void Register(TypeAdapterConfig config)
   {
      config.NewConfig<ProgramSectionType,SelectListItemModel>()
      .Map(x=>x.Value, s=>s.PublicId)
      .Map(x=>x.Label, s=>s.Name);
   }
}
