using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramEpisodes.Services;

public class ProgramEpisodeService : EntityRepository<ProgramEpisode>, IProgramEpisodeService
{
    public ProgramEpisodeService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
