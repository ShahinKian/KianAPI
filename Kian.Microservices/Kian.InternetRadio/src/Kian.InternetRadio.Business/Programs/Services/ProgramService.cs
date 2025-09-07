using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Programs.Services;

public class ProgramService : 
EntityRepository<Program>, IProgramService
{
    public ProgramService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }

    public async Task<bool> IsExistByName(string name,long radioId)
    {
        return await _entity.AnyAsync(x=>x.Title==name && x.CompanyId==radioId);
    }
}
