using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Exceptions;

public interface IValidationResult
{
    public static readonly Error ValidationError=Error.Validation(
        "ValidationError",
        "A validation problem occured.");
    
    Error[] Errors{get;}
}
