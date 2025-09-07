using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.SeriesContents.Services;

public class SeriesContentService : EntityRepository<SeriesContent>, ISeriesContentService
{
    public SeriesContentService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
