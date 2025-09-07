using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using DNTPersianUtils.Core;
using Kian.Core.Domain.Dtos;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.LiveStreams.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.LiveStreams.Mapping;

public class LiveStreamProfile : Profile
{
    public LiveStreamProfile()
    {
        CreateMap<AddLiveStreamViewModel, LiveStream>()
        .ForMember(x => x.Duration, m => m.MapFrom(s => TimeSpan.FromMinutes(s.Duration)));



        CreateMap<EditLiveStreamViewModel, LiveStream>()
        .ForMember(x => x.Duration, m => m.MapFrom(s => TimeSpan.FromMinutes(s.Duration)));

        CreateMap<LiveStream, LiveStreamViewModel>()
        .ForMember(x => x.RealaseDate, m => m.MapFrom(s => s.RealaseDate.ToShortPersianDateString(true)))
        .ForMember(x => x.Duration, m => m.MapFrom(s => s.Duration.ConvertTimeSpanToString()))
        .ForMember(x => x.RadioName, m => m.MapFrom(s => s.Company.Name))
        .ForMember(x => x.RadioId, m => m.MapFrom(s => s.Company.PublicId))
        .ForMember(x => x.StartTime, m => m.MapFrom(s => s.StartTime.ToString("HH:mm:ss")))
        .ForMember(x => x.EndTime, m => m.MapFrom(s => s.EndTime.ToString("HH:mm:ss")));

        CreateMap<LiveStream, SelectListItemModel>()
        .ForMember(s => s.Value, m => m.MapFrom(s => s.Id.ToString()))
        .ForMember(s => s.Label, m => m.MapFrom(s => s.Title.ToString()));
    }
}
