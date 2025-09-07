using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Advertisements.Services;

public class AdvertisementService : EntityRepository<Advertisement>, IAdvertisementService
{
    public AdvertisementService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
