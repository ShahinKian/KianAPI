using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Business.ProgramTypes.Commands;
using Kian.InternetRadio.Business.ProgramTypes.Models;
using Kian.InternetRadio.Business.ProgramTypes.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramTypes.CommandHandlers;



public sealed record CreateProgramTypeCommandHandler :
IRequestHandler<CreateProgramTypeCommand, Result>
{
    private readonly IProgramTypeService _programTypeService;
    private readonly IMapper _mapper;


    public CreateProgramTypeCommandHandler(
        IProgramTypeService programTypeService,
        IMapper mapper)
    {
        _programTypeService = programTypeService;
        _mapper = mapper;
        
    }

    public async Task<Result> Handle(CreateProgramTypeCommand request,
     CancellationToken cancellationToken)
    {
        //Check is Exist
        var isExistProgramType=await _programTypeService.IsExistName(request.addModel.Name);
        if(isExistProgramType) return Result.Failure(RadioErrors.ConfilctProgramType(request.addModel.Name));
        
        var programType = _mapper.Map<ProgramType>(request.addModel);
        await _programTypeService.AddAsync(programType, cancellationToken);

        return Result.Success();
    }
}
