using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Programs.Services;

public interface IProgramService:IEntityRepository<Program>
{
    Task<bool> IsExistByName(string name,long radioId);
}
