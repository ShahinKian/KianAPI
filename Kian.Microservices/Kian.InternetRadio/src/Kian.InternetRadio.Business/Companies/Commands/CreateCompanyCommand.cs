
using Kian.Core;
using Kian.InternetRadio.Business.Companies.Models;
using Kian.InternetRadio.Business.Companies.Services;

using MediatR;

namespace Kian.InternetRadio.Business.Companies.Commands;

public sealed record CreateCompanyCommand(
    AddCompanyViewModel model
):IRequest<Result>
{
  
}



