using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation;
using Kian.InternetRadio.Business.Companies.Commands;

namespace Kian.InternetRadio.Business.Companies.Validations;

public class CreateCompanyCommandValidator : 
   AbstractValidator<CreateCompanyCommand>
{
    public CreateCompanyCommandValidator()
    {
        RuleFor(x=>x.model.Name).NotEmpty()
        .WithMessage("نام رادیو اینترنتی را وارد کنید");

    }
}
