using Microsoft.AspNetCore.Diagnostics;
using SupportAgent.Application.Common;

namespace SupportAgent.API.Errors;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, errors) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, exception.Message, null),
            ForbiddenException => (StatusCodes.Status403Forbidden, exception.Message, null),
            AppValidationException validation => (StatusCodes.Status400BadRequest, validation.Message, validation.Errors),
            _ => (StatusCodes.Status500InternalServerError, "Something went wrong.", null)
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception");
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(new
        {
            title,
            status,
            errors
        }, cancellationToken);
        return true;
    }
}
