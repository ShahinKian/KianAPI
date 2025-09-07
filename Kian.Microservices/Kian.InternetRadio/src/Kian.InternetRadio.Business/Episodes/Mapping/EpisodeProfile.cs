using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.Episodes.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Episodes.Mapping;

public class EpisodeProfile : Profile
{
    public EpisodeProfile()
    {
        CreateMap<AddEpisodeViewModel, Episode>()
        .ForMember(x => x.SeasonId, m => m.Ignore());

        CreateMap<Episode, EpisodeViewModel>();
        CreateMap<EditEpisodeViewModel, Episode>();
    }
   
}
