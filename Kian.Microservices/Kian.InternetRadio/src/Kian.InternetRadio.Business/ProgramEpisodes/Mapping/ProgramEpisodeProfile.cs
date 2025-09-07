using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using DNTPersianUtils.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.ProgramEpisodes.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramEpisodes.Mapping;

public class ProgramEpisodeProfile : Profile
{
    public ProgramEpisodeProfile()
    {
        CreateMap<AddProgramEpisodeViewModel, ProgramEpisode>()
        .ForMember(x=>x.ProgramId,m=>m.Ignore())
        .ForMember(x=>x.Duration,m=>m.MapFrom(s=>TimeSpan.FromMinutes(s.Duration)));

        CreateMap<ProgramEpisode, ProgramEpisodeViewModel>()
        .ForMember(x=>x.ProgramId,m=>m.MapFrom(s=>s.Program.PublicId))
        .ForMember(x=>x.RealaseDate,m=>m.MapFrom(s=>s.RealaseDate.ToShortPersianDateString(true)))
        .ForMember(x=>x.Duration,m=>m.MapFrom(s=>s.Duration.ConvertTimeSpanToString()))
        .ForMember(x=>x.StartTime,m=>m.MapFrom(s=>s.StartTime.ToString("HH:mm:ss")))
        .ForMember(x=>x.EndTime,m=>m.MapFrom(s=>s.EndTime.ToString("HH:mm:ss")));
    }
}
