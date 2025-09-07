using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.ProgramEpisodes.Query;
using Kian.InternetRadio.Business.ProgramEpisodes.Services;
using Kian.InternetRadio.Business.Programs.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.ProgramEpisodes.QueryHandler;

public record ProgramEpisodSelectQueryHandler :
IRequestHandler<ProgramEpisodSelectQuery, Result<List<SelectListItemModel>>>
{
    private readonly IProgramEpisodeService _programEpisodeService;
    private readonly IProgramService _programService;
    private readonly IMapper _mapper;

    public ProgramEpisodSelectQueryHandler(
        IProgramEpisodeService programEpisodeService,
        IProgramService programService,
        IMapper mapper)
    {
        _programEpisodeService = programEpisodeService;
        _programService = programService;
        _mapper = mapper;
    }

    public async Task<Result<List<SelectListItemModel>>> Handle(
        ProgramEpisodSelectQuery request, 
        CancellationToken cancellationToken)
    {
        var programId = await _programService.FindBaseId(request.programId);
        var resultSelectItems=await _programEpisodeService.GetAllQueryable()
        .Where(x=>x.ProgramId==programId)
        .ProjectTo<SelectListItemModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);

        return Result.Success(resultSelectItems);
    }
}
