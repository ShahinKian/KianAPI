using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.SingleContents.Services;

public class SingleContentService : EntityRepository<SingleContent>, ISingleContentService
{
    public SingleContentService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
