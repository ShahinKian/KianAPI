using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramInTags.Services;

public class ProgramTagService : 
BasicRepository<ProgramInTag>, IProgramTagService
{
    public ProgramTagService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
