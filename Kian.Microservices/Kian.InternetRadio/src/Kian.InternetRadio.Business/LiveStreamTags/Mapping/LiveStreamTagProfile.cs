using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.LiveSteamTags.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.LiveSteamTags.Mapping;

public class LiveStreamTagProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
      config.NewConfig<AddLiveStreamTagViewModel,LiveStream>();
      config.NewConfig<LiveStreamInTag,LiveStreamTagViewModel>()
      .Map(x=>x.TagId, s=>s.Tag.Id.ToString())
      .Map(x=>x.TagName, s=>s.Tag.Name);
    }
}

