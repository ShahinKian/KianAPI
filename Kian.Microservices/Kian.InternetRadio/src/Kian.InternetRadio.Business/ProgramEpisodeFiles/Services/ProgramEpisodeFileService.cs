using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramEpisodeFiles.Services;

public class ProgramEpisodeFileService : EntityRepository<ProgramEpisodeFile>, IProgramEpisodeFileService
{
    public ProgramEpisodeFileService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
