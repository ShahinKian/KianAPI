using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.DataAccess;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Companies.Commands;
using Kian.InternetRadio.Business.Companies.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Companies.CommandHandlers;

public class UpdateCompanyCommandHandler :
IRequestHandler<UpdateCompanyCommand, Result>
{
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;


    public UpdateCompanyCommandHandler(
        ICompanyService companyService,
        IMapper mapper,
        IFileUpladService fileUpladService)
    {
        _companyService = companyService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
    }

    public async Task<Result> Handle(UpdateCompanyCommand request, CancellationToken cancellationToken)
    {

        var findRadio = await _companyService.GetByPublicIdAsync(request.model.PublicId);
        if (findRadio is null) return Result.Failure(RadioErrors.FindRadio(request.model.PublicId));

        if (request.model.LogoFile.HasFile())
        {
            var resultUpload = await _fileUpladService.FileUpload(request.model.LogoFile, "Radio");
            if (!string.IsNullOrEmpty(resultUpload))
            {
                request.model.Logo = resultUpload;
            }
        }else{
             request.model.Logo = findRadio.Logo;
        }

        _mapper.Map(request.model, findRadio);


        return Result.Success();


    }
}
