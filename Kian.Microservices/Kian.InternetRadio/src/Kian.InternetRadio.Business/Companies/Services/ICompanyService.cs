using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Business.Companies.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Companies.Services;

public interface ICompanyService : IEntityRepository<Company>
{
    Task<bool> IsExistInDb(string radioName);

}
