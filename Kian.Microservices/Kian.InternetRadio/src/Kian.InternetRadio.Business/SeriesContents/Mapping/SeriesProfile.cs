using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.SeriesContents.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.SeriesContents.Mapping;

public class SeriesProfile : Profile
{
    public SeriesProfile()
    {
        CreateMap<AddSeriesViewModel, SeriesContent>()
        .ForMember(x => x.VodCenterId, m => m.Ignore());

        CreateMap<SeriesContent, SeriesViewModel>();
        CreateMap<EditSeriesViewModel, SingleContent>();
    }
   
}
