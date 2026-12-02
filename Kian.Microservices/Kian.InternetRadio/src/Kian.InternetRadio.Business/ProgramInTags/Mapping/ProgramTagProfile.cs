using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.ProgramInTags.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramInTags.Mapping;

public class ProgramTagProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
      config.NewConfig<AddProgramTagViewModel,ProgramInTag>();
      config.NewConfig<ProgramInTag,ProgramTagViewModel>()
      .Map(x=>x.TagName, s=>s.Tag.Name)
      .Map(x=>x.TagId, s=>s.Tag.Id);
    }
}
