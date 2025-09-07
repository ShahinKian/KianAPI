using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Programs.Models;
using MediatR;

namespace Kian.InternetRadio.Business.Programs.Query;

public record ProgramListQuery(Guid? radioId,int pageNumber,int pageSize):
IRequest<Result<PagedList<ProgramViewModel>>>
{
    
}
