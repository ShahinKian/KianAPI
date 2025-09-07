using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using DNTPersianUtils.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.Companies.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Companies.Mapping;

public class CompanyProfile : Profile
{
    public CompanyProfile()
    {
        CreateMap<AddCompanyViewModel,Company>();
        CreateMap<EditCompanyViewModel,Company>();
        CreateMap<Company,CompanyViewModel>()
        .ForMember(x=>x.DeletedOnUtc,m=>m.MapFrom(s=>s.DeletedOnUtc.ToShortPersianDateString(DateTimeOffsetPart.IranLocalDateTime)));
        CreateMap<Company,SelectListItemModel>()
        .ForMember(x=>x.Value,m=>m.MapFrom(s=>s.PublicId))
        .ForMember(x=>x.Label,m=>m.MapFrom(s=>s.Name));
    }
}
