using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.Companies.Commands;

public record DeleteCompanyCommand(Guid id):
  IRequest<Result>
{
   
}
