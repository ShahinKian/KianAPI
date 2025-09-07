using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using MediatR;


namespace Kian.InternetRadio.Business.Programs.Query;

public record SelectProgramQuery(Guid? radioId):
IRequest<Result<List<SelectListItemModel>>>
{
    
}
