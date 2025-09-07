using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.ProgramTypes.Query;
using Kian.InternetRadio.Business.ProgramTypes.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.ProgramTypes.QueryHandler;

public sealed record SelectProgramTypeQueryHandler : IRequestHandler<SelectProgramTypeQuery, Result<List<SelectListItemModel>>>
{
    private readonly IProgramTypeService _programTypeService;
    private readonly IMapper _mapper;

    public SelectProgramTypeQueryHandler(IProgramTypeService programTypeService,IMapper mapper)
    {
        _programTypeService = programTypeService;
        _mapper = mapper;
    }

    public async Task<Result<List<SelectListItemModel>>> Handle(SelectProgramTypeQuery request, CancellationToken cancellationToken)
    {
        var selectItems=await _programTypeService.GetAllQueryable()
        .ProjectTo<SelectListItemModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);
        return Result.Success(selectItems);
    }
}
