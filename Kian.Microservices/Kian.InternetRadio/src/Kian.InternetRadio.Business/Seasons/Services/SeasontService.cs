using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Seasons.Services;

public class SeasonService : EntityRepository<Season>, ISeasonService
{
    public SeasonService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
