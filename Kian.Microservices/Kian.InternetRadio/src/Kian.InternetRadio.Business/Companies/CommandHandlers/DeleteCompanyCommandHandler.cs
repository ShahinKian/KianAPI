using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Companies.Commands;
using Kian.InternetRadio.Business.Companies.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Companies.CommandHandlers;

public record DeleteCompanyCommandHandler : IRequestHandler<DeleteCompanyCommand, Result>
{
    private readonly ICompanyService _companyService;

    public DeleteCompanyCommandHandler(ICompanyService companyService)
    {
        _companyService = companyService;
    }

    public async Task<Result> Handle(DeleteCompanyCommand request, CancellationToken cancellationToken)
    {
        var findRadio=await _companyService.GetByPublicIdAsync(request.id);
        if(findRadio is null) return Result.Failure(RadioErrors.FindRadio(request.id));

        await _companyService.DeleteByPublicIdAsync(request.id);

        return Result.Success();
    }
}
