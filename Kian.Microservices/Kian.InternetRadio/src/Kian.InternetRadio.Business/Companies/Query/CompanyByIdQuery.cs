using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Companies.Models;
using MediatR;

namespace Kian.InternetRadio.Business.Companies.Query;

public record CompanyByIdQuery(Guid radioPId):
IRequest<Result<CompanyViewModel>>
{
   
}
