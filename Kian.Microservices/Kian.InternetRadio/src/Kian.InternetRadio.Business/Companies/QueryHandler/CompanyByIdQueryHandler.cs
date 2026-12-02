using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.Companies.Models;
using Kian.InternetRadio.Business.Companies.Query;
using Kian.InternetRadio.Business.Companies.Services;
using MediatR;
using Microsoft.Extensions.ObjectPool;

namespace Kian.InternetRadio.Business.Companies.QueryHandler;

public record CompanyByIdQueryHandler :
IRequestHandler<CompanyByIdQuery, Result<CompanyViewModel>>
{
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;

    public CompanyByIdQueryHandler(ICompanyService companyService,IMapper mapper)
    {
        _companyService = companyService;
        _mapper = mapper;
    }

    public async Task<Result<CompanyViewModel>> Handle(CompanyByIdQuery request, CancellationToken cancellationToken)
    {
        var selectedCompany=await _companyService.GetByPublicIdAsync(request.radioPId);
        var resultSelectedCompany=_mapper.Map<CompanyViewModel>(selectedCompany);
        return Result.Success(resultSelectedCompany);
    }
}
