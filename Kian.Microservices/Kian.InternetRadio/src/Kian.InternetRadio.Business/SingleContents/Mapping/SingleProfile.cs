using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.SingleContents.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.SingleContents.Mapping;

public class SingleProfile : Profile
{
    public SingleProfile()
    {
        CreateMap<AddSingleViewModel, SingleContent>()
        .ForMember(x => x.VodCenterId, m => m.Ignore());

        CreateMap<SingleContent, SingleViewModel>();
        CreateMap<EditSingleViewModel, SingleContent>();
    }
   
}
