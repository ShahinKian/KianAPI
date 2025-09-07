using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Companies.Services;

public class CompanyService : EntityRepository<Company>, ICompanyService
{
    public CompanyService(IUnitOfWork unitOfWork) 
    : base(unitOfWork)
    {

    }

    public async Task<bool> IsExistInDb(string radioName)
    {
 
        return await _entity.AnyAsync(x=>x.Name==radioName);
    }
}
