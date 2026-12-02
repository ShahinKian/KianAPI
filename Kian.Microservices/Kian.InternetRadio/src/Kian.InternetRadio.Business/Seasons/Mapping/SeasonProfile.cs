using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.Seasons.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Seasons.Mapping;

public class SeasonProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddSeasonViewModel, Season>()
        .Ignore(x => x.SeriesContentId);

        config.NewConfig<Season, SeasonViewModel>();
        config.NewConfig<EditSeasonViewModel, Season>();
    }
   
}
