using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.MediaFiles.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.MediaFiles.Mapping;

public class MediaFileProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddMediaFileViewModel, MediaFile>()
        .Ignore(x => x.SingleContentId)
        .Ignore(x => x.EpisodeId);

        config.NewConfig<MediaFile, MediaFileViewModel>();
        config.NewConfig<EditMediaFileViewModel, MediaFile>();
    }
   
}
