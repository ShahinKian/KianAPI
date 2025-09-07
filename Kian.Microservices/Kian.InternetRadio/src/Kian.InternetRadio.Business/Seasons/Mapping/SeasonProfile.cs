using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.Seasons.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Seasons.Mapping;

public class SeasonProfile : Profile
{
    public SeasonProfile()
    {
        CreateMap<AddSeasonViewModel, Season>()
        .ForMember(x => x.SeriesContentId, m => m.Ignore());

        CreateMap<Season, SeasonViewModel>();
        CreateMap<EditSeasonViewModel, Season>();
    }
   
}
