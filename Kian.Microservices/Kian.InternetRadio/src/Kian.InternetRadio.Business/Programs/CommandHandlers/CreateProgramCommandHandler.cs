using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.ProgramInTags.Commands;
using Kian.InternetRadio.Business.ProgramInTags.Models;
using Kian.InternetRadio.Business.Programs.Commands;
using Kian.InternetRadio.Business.Programs.Services;
using Kian.InternetRadio.Business.ProgramTypes.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.Programs.CommandHandlers;

public record CreateProgramCommandHandler :
IRequestHandler<CreateProgramCommand, Result>
{
    private readonly IProgramService _programService;
    private readonly ICompanyService _companyService;
    private readonly IProgramTypeService _programTypeService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;
    private readonly ISender _sender;

    public CreateProgramCommandHandler(IProgramService programService,
    ICompanyService companyService,
    IProgramTypeService programTypeService,
    IMapper mapper,
    IFileUpladService fileUpladService, ISender sender)
    {
        _programService = programService;
        _companyService = companyService;
        _programTypeService = programTypeService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
        _sender = sender;
    }

    public async Task<Result> Handle(CreateProgramCommand request, CancellationToken cancellationToken)
    {
        //find CompanyId
        var companyId = await _companyService.FindBaseId(request.addModel.RadioId);
        //check is exist in db
        var checkIsExist = await _programService.IsExistByName(request.addModel.Title, companyId);
        if (checkIsExist) return Result.Failure(RadioErrors.ConfilctProgram(request.addModel.Title, companyId));

        //find programTypeId
        var programTypeId = await _programTypeService.FindBaseId(request.addModel.ProgramTypeId);
        var programMapped = _mapper.Map<Program>(request.addModel);
        programMapped.CompanyId = companyId;
        programMapped.ProgramTypeId = programTypeId;
        //Check if poster file is exist
        if (request.addModel.PosterFile.HasFile())
        {
            var resultPosterFile = await _fileUpladService.FileUpload(request.addModel.PosterFile, "ProgramPosters");
            programMapped.PosterFilePath = resultPosterFile;
        }

        // insert live stream into db
        var resultValue = await _programService.AddWithReturnAsync(programMapped, cancellationToken);

        //check inserted and has tagnames
        if (resultValue != null && request.addModel.TagNames.Count > 0)
        {
            var createTags = new AddProgramTagViewModel
            {
                ProgramId = resultValue.Id,
                TagNames = request.addModel.TagNames
            };

            var programTagResult = await _sender.Send(new ProgramTagCommand(createTags));
            if (programTagResult.IsFailure) return programTagResult;
        }

        return Result.Success();
    }
}
