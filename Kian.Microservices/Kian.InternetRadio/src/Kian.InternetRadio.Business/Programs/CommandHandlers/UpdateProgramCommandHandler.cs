using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.ProgramInTags.Commands;
using Kian.InternetRadio.Business.ProgramInTags.Models;
using Kian.InternetRadio.Business.ProgramInTags.Services;
using Kian.InternetRadio.Business.Programs.Commands;
using Kian.InternetRadio.Business.Programs.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Programs.CommandHandlers;

public record UpdateProgramCommandHandler :
IRequestHandler<UpdateProgramCommand, Result>
{
    private readonly IProgramService _programService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;
    private readonly IProgramTagService _programTagService;
    private readonly ISender _sender;

    public UpdateProgramCommandHandler(IProgramService programService,
    IMapper mapper,
    IFileUpladService fileUpladService,
    IProgramTagService programTagService, 
    ISender sender)
    {
        _programService = programService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
        _programTagService = programTagService;
        _sender = sender;
    }

    public async Task<Result> Handle(
        UpdateProgramCommand request,
        CancellationToken cancellationToken)
    {
        var findProgram = await _programService.GetByPublicIdAsync(request.editModel.PublicId);
        if (findProgram is null) return Result.Failure(RadioErrors.FindProgram(request.editModel.PublicId));

        //Ge programId
        var programId = await _programService.FindBaseId(request.editModel.PublicId);
        if (request.editModel.PosterFile.HasFile())
        {
            var resultPoster = await _fileUpladService.FileUpload(request.editModel.PosterFile, "ProgramPosters");
            request.editModel.PosterFilePath = resultPoster;
        }
        else
        {
            request.editModel.PosterFilePath = findProgram.PosterFilePath;
        }
        
                if (request.editModel.TagNames.Count > 0)
        {
            //get old tags
            var getOldTag = await _programTagService.GetAllQueryable()
            .Where(x => x.ProgramId == programId)
            .ToListAsync();
            //remove all old tag with livestream
            _programTagService.DeleteAll(getOldTag);
            var editTags = new AddProgramTagViewModel
            {
                ProgramId = programId,
                TagNames = request.editModel.TagNames

            };

            var programTagResult = await _sender.Send(new ProgramTagCommand(editTags));
            if (programTagResult.IsFailure) return programTagResult;
        }
        _mapper.Map(request.editModel,findProgram);

        return Result.Success();
    }
}
