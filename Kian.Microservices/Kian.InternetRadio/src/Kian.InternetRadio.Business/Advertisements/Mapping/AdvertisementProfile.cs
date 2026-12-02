using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.Advertisements.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Advertisements.Mapping;

public class AdvertisementProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddAdvertisementViewModel, Advertisement>();
    }


}
