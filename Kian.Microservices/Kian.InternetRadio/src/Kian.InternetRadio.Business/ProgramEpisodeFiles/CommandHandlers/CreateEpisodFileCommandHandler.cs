using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.ProgramEpisodeFiles.Commands;
using Kian.InternetRadio.Business.ProgramEpisodeFiles.Services;
using Kian.InternetRadio.Business.ProgramEpisodes.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;
using Microsoft.IdentityModel.Tokens;

namespace Kian.InternetRadio.Business.ProgramEpisodeFiles.CommandHandlers;

public class CreateEpisodFileCommandHandler : 
IRequestHandler<CreateEpisodFileCommand, Result>
{
    private readonly IProgramEpisodeFileService _episodeFileService;
    private readonly IFileUpladService _fileUpladService;
    private readonly IProgramEpisodeService _programEpisodeService;
    private readonly IMapper _mapper;

    public CreateEpisodFileCommandHandler(IProgramEpisodeFileService episodeFileService,
    IFileUpladService fileUpladService,
    IProgramEpisodeService programEpisodeService,
    IMapper mapper)
    {
        _episodeFileService = episodeFileService;
        _fileUpladService = fileUpladService;
        _programEpisodeService = programEpisodeService;
        _mapper = mapper;
    }

    public async Task<Result> Handle(CreateEpisodFileCommand request, CancellationToken cancellationToken)
    {
        var programEpisodId = await _programEpisodeService.FindBaseId(request.AddModel.ProgramEpisodeId);
        var episodeFile=_mapper.Map<ProgramEpisodeFile>(request.AddModel);
        episodeFile.ProgramEpisodeId = programEpisodId;
        episodeFile.CreatedDateTime=DateTimeOffset.UtcNow;
        episodeFile.ModifiedDateTime=DateTimeOffset.UtcNow;
        if(request.AddModel.EpisodeFile.HasFile())
        {
            var resultEpisodPath=await _fileUpladService.FileUpload(
                request.AddModel.EpisodeFile,
                "EpisodeFiles"
            );
            if(!string.IsNullOrEmpty(resultEpisodPath))
            {
                episodeFile.FilePath=resultEpisodPath;
            }
           
        }
        await _episodeFileService.AddAsync(episodeFile);
        return Result.Success();
    }
}
