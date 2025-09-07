using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Exceptions;

public sealed class ValidationResult : Result, IValidationResult
{
    private ValidationResult(Error[] errors)
    :base(false,IValidationResult.ValidationError)=>
    Errors=errors;
    public Error[] Errors {get;}

    public static ValidationResult WithErrors(Error[] errors)=>new(errors);
}
