using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.VodCenters.Services;

public class VodCenterService : EntityRepository<VodCenter>, IVodCenterService
{
    public VodCenterService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
