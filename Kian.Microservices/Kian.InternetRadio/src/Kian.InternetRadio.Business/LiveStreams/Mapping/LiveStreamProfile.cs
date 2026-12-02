using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using DNTPersianUtils.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.LiveStreams.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.LiveStreams.Mapping;

public class LiveStreamProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddLiveStreamViewModel, LiveStream>()
        .Map(x => x.Duration, s => TimeSpan.FromMinutes(s.Duration));



        config.NewConfig<EditLiveStreamViewModel, LiveStream>()
        .Map(x => x.Duration, s => TimeSpan.FromMinutes(s.Duration));

        config.NewConfig<LiveStream, LiveStreamViewModel>()
        .Map(x => x.RealaseDate, s => s.RealaseDate.ToShortPersianDateString(true))
        .Map(x => x.Duration, s => s.Duration.ConvertTimeSpanToString())
        .Map(x => x.RadioName, s => s.Company.Name)
        .Map(x => x.RadioId, s => s.Company.PublicId)
        .Map(x => x.StartTime, s => s.StartTime.ToString("HH:mm:ss"))
        .Map(x => x.EndTime, s => s.EndTime.ToString("HH:mm:ss"));

        config.NewConfig<LiveStream, SelectListItemModel>()
        .Map(s => s.Value, s => s.Id.ToString())
        .Map(s => s.Label, s => s.Title.ToString());
    }
}
