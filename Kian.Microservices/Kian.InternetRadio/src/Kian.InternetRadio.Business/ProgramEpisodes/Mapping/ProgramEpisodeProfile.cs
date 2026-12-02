using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using DNTPersianUtils.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.ProgramEpisodes.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramEpisodes.Mapping;

public class ProgramEpisodeProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddProgramEpisodeViewModel, ProgramEpisode>()
        .Ignore(x=>x.ProgramId)
        .Map(x=>x.Duration, s=>TimeSpan.FromMinutes(s.Duration));

        config.NewConfig<ProgramEpisode, ProgramEpisodeViewModel>()
        .Map(x=>x.ProgramId, s=>s.Program.PublicId)
        .Map(x=>x.RealaseDate, s=>s.RealaseDate.ToShortPersianDateString(true))
        .Map(x=>x.Duration, s=>s.Duration.ConvertTimeSpanToString())
        .Map(x=>x.StartTime, s=>s.StartTime.ToString("HH:mm:ss"))
        .Map(x=>x.EndTime, s=>s.EndTime.ToString("HH:mm:ss"));
    }
}
