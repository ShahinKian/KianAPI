using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.Companies.Query;
using Kian.InternetRadio.Business.Companies.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Companies.QueryHandler;

public class SelectCompanyItemQueryHandler :
IRequestHandler<SelectCompanyItemQuery, Result<List<SelectListItemModel>>>
{
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;

    public SelectCompanyItemQueryHandler(ICompanyService companyService,
    IMapper mapper)
    {
        _companyService = companyService;
        _mapper = mapper;
    }

    public async Task<Result<List<SelectListItemModel>>> Handle(SelectCompanyItemQuery request,
     CancellationToken cancellationToken)
    {


        var items=await _companyService.GetAllQueryable()
        .OrderByDescending(x => x.Id)
        .ProjectTo<SelectListItemModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);
        
       return Result.Success<List<SelectListItemModel>>(items);
    }
}
