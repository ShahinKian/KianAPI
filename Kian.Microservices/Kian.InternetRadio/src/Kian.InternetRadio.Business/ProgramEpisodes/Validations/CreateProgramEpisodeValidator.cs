using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation;
using Kian.InternetRadio.Business.ProgramEpisodes.Commands;


namespace Kian.InternetRadio.Business.ProgramEpisodes.Validations;

public class CreateProgramEpisodeValidator :
AbstractValidator<CreateProgramEpisodeCommand>
{
    public CreateProgramEpisodeValidator()
    {
        RuleFor(x=>x.addModel.Title).NotEmpty().WithMessage("نام را وارد کنید");
        
    }
}
