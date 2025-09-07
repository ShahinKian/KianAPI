using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation;
using Kian.InternetRadio.Business.ProgramTypes.Commands;

namespace Kian.InternetRadio.Business.ProgramTypes.Validations;

public class CreateProgramTypeCommandValidator :
AbstractValidator<CreateProgramTypeCommand>
{
    public CreateProgramTypeCommandValidator()
    {
        RuleFor(x=>x.addModel.Name)
        .NotEmpty()
        .WithMessage("نام نوع برنامه را وارد کنید");
    }
}
