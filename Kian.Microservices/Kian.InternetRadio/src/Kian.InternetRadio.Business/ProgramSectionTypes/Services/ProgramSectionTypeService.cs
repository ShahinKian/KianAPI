using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramSectionTypes.Services;

public class ProgramSectionTypeService : EntityRepository<ProgramSectionType>, IProgramSectionTypeService
{
    public ProgramSectionTypeService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
