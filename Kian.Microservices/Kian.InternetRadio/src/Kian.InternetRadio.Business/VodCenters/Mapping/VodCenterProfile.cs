using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.VodCenters.Models;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Kian.InternetRadio.Business.VodCenters.Mapping;

public class VodCenterProfile : Profile
{
    public VodCenterProfile()
    {
        CreateMap<AddVodCenterViewModel, VodCenter>()
        .ForMember(x => x.CompanyId, m => m.Ignore());

        CreateMap<VodCenter, VodCenterViewModel>()
        .ForMember(x => x.CompanyId, m => m.MapFrom(s => s.Company.PublicId))
        .ForMember(x=>x.CompanyName,m=>m.MapFrom(s=>s.Company.Name));
         
        CreateMap<EditVodCenterViewModel, VodCenter>()
        .ForMember(x => x.CompanyId, m => m.Ignore());


        CreateMap<VodCenter, SelectListItem>()
        .ForMember(x => x.Value, m => m.MapFrom(s => s.PublicId))
        .ForMember(x => x.Text, m => m.MapFrom(s => s.Name));
    }
}
