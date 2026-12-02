using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Business.Tags.Commands;
using Kian.InternetRadio.Business.Tags.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Tags.CommandHandlers;

public record CreateTagCommandHandler :
IRequestHandler<CreateTagCommand, Result<long>>
{
    private readonly ITagService _tagService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public CreateTagCommandHandler(
        ITagService tagService,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _tagService = tagService;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<Result<long>> Handle(CreateTagCommand request, CancellationToken cancellationToken)
    {

        //check model
        if (request.addModel is null) return Result.Failure<long>(RadioErrors.ModelIsNUll(request.addModel));

        //find tag with name
        var tag = await _tagService.FindByName(request.addModel.Name);

        //if tag null add new tag
        if (tag is null)
        {
            tag = _mapper.Map<Tag>(request.addModel);
            tag.PublicId = Guid.NewGuid();
            await _tagService.AddAsync(tag, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(tag.Id);
    }
}
