using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.SingleContents.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.SingleContents.Mapping;

public class SingleProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddSingleViewModel, SingleContent>()
        .Ignore(x => x.VodCenterId);

        config.NewConfig<SingleContent, SingleViewModel>();
        config.NewConfig<EditSingleViewModel, SingleContent>();
    }
   
}
