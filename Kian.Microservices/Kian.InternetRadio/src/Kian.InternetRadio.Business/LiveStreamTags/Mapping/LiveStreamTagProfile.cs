using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.LiveSteamTags.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.LiveSteamTags.Mapping;

public class LiveStreamTagProfile : Profile
{
    public LiveStreamTagProfile()
    {
      CreateMap<AddLiveStreamTagViewModel,LiveStream>();
      CreateMap<LiveStreamInTag,LiveStreamTagViewModel>()
      .ForMember(x=>x.TagId,m=>m.MapFrom(s=>s.Tag.Id.ToString()))
      .ForMember(x=>x.TagName,m=>m.MapFrom(s=>s.Tag.Name));
    }
}

