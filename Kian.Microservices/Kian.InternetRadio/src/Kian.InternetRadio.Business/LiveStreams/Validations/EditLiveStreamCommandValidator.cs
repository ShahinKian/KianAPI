using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentValidation;
using Kian.InternetRadio.Business.LiveStreams.Commands;

namespace Kian.InternetRadio.Business.LiveStreams.Validations;

public class EditLiveStreamCommandValidator :
AbstractValidator<EditLiveStreamCommand>
{
    public EditLiveStreamCommandValidator()
    {
        RuleFor(x => x.editModel.Title).NotEmpty().WithMessage("نام برنامه زنده را وارد کنید");
    }
}
