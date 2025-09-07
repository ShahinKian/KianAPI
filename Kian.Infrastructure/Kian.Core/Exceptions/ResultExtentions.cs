using Microsoft.AspNetCore.Http;

namespace Kian.Core.Exceptions;

public static class ResultExtentions
{
    public static IResult ToErrorResult(this Result result)
    {
        if(result.IsSuccess)
        {
            throw new InvalidOperationException();
        }
        return result.Error.Type switch
        {
            ErrorType.NotFound => HandleNotFoundError(result.Error),
            ErrorType.Conflict => Results.Conflict(result.Error),
            ErrorType.Forbidden => Results.Forbid(),
            ErrorType.Validation => HandleValidationError(result.Error),
            ErrorType.Unauthorized=>HandleUnauthorizedError(result.Error),
            _ => HandleUnkhownError(result.Error)
        };
    }


    public static IResult Match(
        this Result result,
        Func<IResult> onSuccess)
    {
       return result.IsSuccess ?onSuccess():result.ToErrorResult();
    }

    private static IResult HandleValidationError(Error error)
    {
        var details = new
        {
            Type = "https://tools.ietf.org/html/rfc7231#section-6.5.1",
            Title = "One or more validation errors occurred.",
            StatusCode = StatusCodes.Status400BadRequest,
            Errors = error.Description
        };
        return Results.BadRequest(details);
    }

    private static IResult HandleNotFoundError(Error error)
    {
        var details = new
        {
            Type = "https://tools.ietf.org/html/rfc7231#section-6.5.4",
            Title = "The specified resource was not found .",
            StatusCode = StatusCodes.Status404NotFound,
            Errors = error.Description
        };
        return Results.NotFound(details);
    }

    private static IResult HandleUnkhownError(Error error)
    {
        var details = new
        {
            Type = "https://tools.ietf.org/html/rfc7231#section-6.6.1",
            Title = "An error occurred while processing your request.",
            StatusCode = StatusCodes.Status500InternalServerError
        };

        return Results.Problem(
            title: details.Title,
            type: details.Type,
            statusCode: details.StatusCode,
            extensions: new Dictionary<string, object>{
                {error.Code,error.Description}
            });
    }

    private static IResult HandleUnauthorizedError(Error error)
    {
        var details = new
        {
            Type = "https://tools.ietf.org/html/rfc7235#section-3.1",
            Title = "Unauthorized",
            StatusCode = StatusCodes.Status401Unauthorized,
            Errors = error.Description
        };
        return Results.Json(details,statusCode:StatusCodes.Status401Unauthorized);
    }

}
