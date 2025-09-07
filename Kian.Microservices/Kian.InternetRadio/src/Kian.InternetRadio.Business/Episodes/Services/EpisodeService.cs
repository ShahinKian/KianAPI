using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Episodes.Services;

public class EpisodeService : EntityRepository<Episode>, IEpisodeService
{
    public EpisodeService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
