using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.Tags.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Tags.Mapping;

public class TagProfile : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
      config.NewConfig<AddTagViewModel,Tag>();         
    }
}
