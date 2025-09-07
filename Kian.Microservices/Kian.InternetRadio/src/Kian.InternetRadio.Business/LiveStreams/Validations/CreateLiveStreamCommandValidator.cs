using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation;
using Kian.InternetRadio.Business.LiveStreams.Commands;

namespace Kian.InternetRadio.Business.LiveStreams.Validations;

public class CreateLiveStreamCommandValidator :
AbstractValidator<CreateLiveStreamCommand>
{
    public CreateLiveStreamCommandValidator()
    {
        RuleFor(x => x.addModel.Title).NotEmpty().WithMessage("نام برنامه زنده را وارد کنید");
        RuleFor(x => x.addModel.LiveUrl).NotEmpty().WithMessage("لینک برنامه را وارد کنید");

    }
}
