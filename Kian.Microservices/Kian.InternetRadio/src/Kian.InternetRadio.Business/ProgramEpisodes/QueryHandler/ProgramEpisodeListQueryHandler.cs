using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramEpisodes.Models;
using Kian.InternetRadio.Business.ProgramEpisodes.Query;
using Kian.InternetRadio.Business.ProgramEpisodes.Services;
using Kian.InternetRadio.Business.Programs.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.ProgramEpisodes.QueryHandler;

public record ProgramEpisodeListQueryHandler :
IRequestHandler<ProgramEpisodListQuery, Result<List<ProgramEpisodeViewModel>>>
{
    private readonly IProgramEpisodeService _programEpisodeService;
    private readonly IProgramService _programService;
    private readonly IMapper _mapper;

    public ProgramEpisodeListQueryHandler(
        IProgramEpisodeService programEpisodeService,
        IProgramService programService,
        IMapper mapper)
    {
        _programEpisodeService = programEpisodeService;
        _programService = programService;
        _mapper = mapper;
    }

    public async Task<Result<List<ProgramEpisodeViewModel>>> Handle(ProgramEpisodListQuery request, CancellationToken cancellationToken)
    {
        var programId = await _programService.FindBaseId(request.programId);
        var resultItems=await _programEpisodeService.GetAllQueryable()
        .Where(x=>x.ProgramId==programId)
        .ProjectTo<ProgramEpisodeViewModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);


        return Result.Success(resultItems);
    }
}
