using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Business.ProgramInTags.Commands;
using Kian.InternetRadio.Business.ProgramInTags.Services;
using Kian.InternetRadio.Business.Programs.Services;
using Kian.InternetRadio.Business.Tags.Commands;
using Kian.InternetRadio.Business.Tags.Models;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramInTags.CommandHandlers;
/// <summary>
/// Create program in tag
/// for color in tag used the this color code: #458B00
/// </summary>
public record ProgramTagCommandHandler :
IRequestHandler<ProgramTagCommand, Result>
{
    private readonly IProgramTagService _programTagService;
    private readonly IProgramService _programService;
    private readonly IMediator _mediator;

    public ProgramTagCommandHandler(
        IProgramTagService programTagService,
        IProgramService programService,
        IMediator mediator)
    {
        _programTagService = programTagService;
        _programService = programService;
        _mediator = mediator;
    }

    public async Task<Result> Handle(ProgramTagCommand request, CancellationToken cancellationToken)
    {
        //check request is not null
        if (request.addModel is null) return Result.Failure(RadioErrors.ModelIsNUll(nameof(request.addModel)));

        //check is program exist
        var program = await _programService.GetByIdAsync(request.addModel.ProgramId);
        if (program is null) return Result.Failure(RadioErrors.FindProgram(request.addModel.ProgramId));

        //add tags
        foreach (var tagName in request.addModel.TagNames)
        {
            var tagModel = new AddTagViewModel
            {
                Name = tagName,
                Color = "#458B00"
            };
            var tagResult = await _mediator.Send(new CreateTagCommand (tagModel));

            if (tagResult.IsSuccess)
            {
                //add assign tag to program
                var programInTag = new ProgramInTag
                {
                    ProgramId = request.addModel.ProgramId,
                    TagId = tagResult.Value
                };
                await _programTagService.AddAsync(programInTag);
            }

        }

        return Result.Success();
    }
}
