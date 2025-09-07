using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.InternetRadio.Business.Companies.Query;
using Kian.InternetRadio.Business.Companies.Models;
using Kian.InternetRadio.Business.Companies.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Kian.Core.Extentions;

namespace Kian.InternetRadio.Business.Companies.QueryHandler;

public class CompanyListQueryHandler :
IRequestHandler<CompanyListQuery, Result<PagedList<CompanyViewModel>>>
{
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;

    public CompanyListQueryHandler(ICompanyService companyService,
    IMapper mapper)
    {
        _companyService = companyService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<CompanyViewModel>>> Handle(CompanyListQuery request,
     CancellationToken cancellationToken)
    {
        var query = _companyService.GetAllQueryable().OrderByDescending(x=>x.Id)
        .ProjectTo<CompanyViewModel>(_mapper.ConfigurationProvider);
        var pagedQuery = await query.ToPagedListAsync(request.pageNumber, request.pageSize, cancellationToken);
        return Result.Success(pagedQuery);
    }
}
