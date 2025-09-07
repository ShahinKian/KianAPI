using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.MediaFiles.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.MediaFiles.Mapping;

public class MediaFileProfile : Profile
{
    public MediaFileProfile()
    {
        CreateMap<AddMediaFileViewModel, MediaFile>()
        .ForMember(x => x.SingleContentId, m => m.Ignore())
        .ForMember(x => x.EpisodeId, m => m.Ignore());

        CreateMap<MediaFile, MediaFileViewModel>();
        CreateMap<EditMediaFileViewModel, MediaFile>();
    }
   
}
