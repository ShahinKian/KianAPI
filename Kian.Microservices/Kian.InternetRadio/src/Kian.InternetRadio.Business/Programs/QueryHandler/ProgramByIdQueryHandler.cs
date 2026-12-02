using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.Programs.Models;
using Kian.InternetRadio.Business.Programs.Query;
using Kian.InternetRadio.Business.Programs.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Programs.QueryHandler;

public record ProgramByIdQueryHandler :
IRequestHandler<ProgramByIdQuery, Result<ProgramViewModel>>
{
    private readonly IProgramService _programService;
    private readonly IMapper _mapper;

    public ProgramByIdQueryHandler(IProgramService programService,IMapper mapper)
    {
        _programService = programService;
        _mapper = mapper;
    }

    public async Task<Result<ProgramViewModel>> Handle(ProgramByIdQuery request, CancellationToken cancellationToken)
    {
        var selectedProgram = await _programService.GetAllQueryable()
        .Include(x => x.Company)
        .Include(x => x.ProgramType)
        .FirstOrDefaultAsync(x=>x.PublicId==request.programId);
        var resultSelectedProgram=_mapper.Map<ProgramViewModel>(selectedProgram);
        return Result.Success(resultSelectedProgram);
    }
}
