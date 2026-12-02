using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.Episodes.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Episodes.Mapping;

public class EpisodeProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddEpisodeViewModel, Episode>()
        .Ignore(x => x.SeasonId);

        config.NewConfig<Episode, EpisodeViewModel>();
        config.NewConfig<EditEpisodeViewModel, Episode>();
    }
   
}
