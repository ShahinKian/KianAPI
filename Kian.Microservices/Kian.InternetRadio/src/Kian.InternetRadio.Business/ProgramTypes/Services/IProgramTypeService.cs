using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramTypes.Services;

public interface IProgramTypeService:
IEntityRepository<ProgramType>
{
    Task<bool> IsExistName(string name);
}
