using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using DNTPersianUtils.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.Companies.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Companies.Mapping;

public class CompanyProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddCompanyViewModel,Company>();
        config.NewConfig<EditCompanyViewModel,Company>();
        config.NewConfig<Company,CompanyViewModel>()
        .Map(x=>x.DeletedOnUtc, s=>s.DeletedOnUtc.ToShortPersianDateString(DateTimeOffsetPart.IranLocalDateTime));
        config.NewConfig<Company,SelectListItemModel>()
        .Map(x=>x.Value, s=>s.PublicId)
        .Map(x=>x.Label, s=>s.Name);
    }
}
