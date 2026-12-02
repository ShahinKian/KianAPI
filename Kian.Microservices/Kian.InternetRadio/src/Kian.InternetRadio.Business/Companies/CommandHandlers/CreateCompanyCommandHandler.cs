using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.Companies.Models;
using Kian.InternetRadio.Business.Companies.Commands;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;
using Kian.Core.Services.Mvc;

namespace Kian.InternetRadio.Business.Companies.CommandHandlers;



public class CreateCompanyCommandHandler :
IRequestHandler<CreateCompanyCommand, Result>
{
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;

    public CreateCompanyCommandHandler(
        ICompanyService companyService,
        IMapper mapper,
        IFileUpladService fileUpladService)
    {
        _companyService = companyService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
    }

    public async Task<Result> Handle(CreateCompanyCommand request, CancellationToken cancellationToken)
    {
        //check is null request
        if (request.model is null) return Result.Failure(RadioErrors.ModelIsNUll(request.model));
        //check is exist in db
        var checkExist = await _companyService.IsExistInDb(request.model.Name);
        if (checkExist)
        {
            return Result.Failure<CompanyViewModel>(RadioErrors.ConfilctRadio(request.model.Name));
        }

        //mapping
        var newRadio = _mapper.Map<Company>(request.model);
        
        //upload logo
        if (request.model.LogoFile!=null&&request.model.LogoFile.Length >0)
        {
            var resultUpload = await _fileUpladService.FileUpload(request.model.LogoFile, "Radios");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                newRadio.Logo=resultUpload;
            }
        }
        //save in db
        await _companyService.AddAsync(newRadio, cancellationToken);

        //result
        return Result.Success();
    }
}

