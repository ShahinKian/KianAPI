using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramSectionTypes.Query;

public record ProgramSectionTypeQuery:
IRequest<Result<List<SelectListItemModel>>>
{
   
}
