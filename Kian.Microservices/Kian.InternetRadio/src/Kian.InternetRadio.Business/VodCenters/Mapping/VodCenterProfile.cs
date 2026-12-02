using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.VodCenters.Models;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Kian.InternetRadio.Business.VodCenters.Mapping;

public class VodCenterProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddVodCenterViewModel, VodCenter>()
        .Ignore(x => x.CompanyId);

        config.NewConfig<VodCenter, VodCenterViewModel>()
        .Map(x => x.CompanyId, s => s.Company.PublicId)
        .Map(x=>x.CompanyName, s=>s.Company.Name);
         
        config.NewConfig<EditVodCenterViewModel, VodCenter>()
        .Ignore(x => x.CompanyId);


        config.NewConfig<VodCenter, SelectListItem>()
        .Map(x => x.Value, s => s.PublicId)
        .Map(x => x.Text, s => s.Name);
    }
}
