using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.SeriesContents.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.SeriesContents.Mapping;

public class SeriesProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddSeriesViewModel, SeriesContent>()
        .Ignore(x => x.VodCenterId);

        config.NewConfig<SeriesContent, SeriesViewModel>();
        config.NewConfig<EditSeriesViewModel, SeriesContent>();
    }
   
}
