using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.ProgramTypes.Services;

public class ProgramTypeService :
EntityRepository<ProgramType>, IProgramTypeService
{
    public ProgramTypeService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }

    public async Task<bool> IsExistName(string name)
    {
        return await _entity.AnyAsync(x=>x.Name==name);
    }
}
