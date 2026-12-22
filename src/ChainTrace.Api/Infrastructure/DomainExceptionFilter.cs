using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Cases;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ChainTrace.Api.Infrastructure;

/// <summary>
/// Maps the domain's own exceptions to ProblemDetails, so controllers stay thin. Only exception
/// types whose messages we write ourselves are mapped: their text is safe to show. Anything else
/// (including ArgumentNullException, which means a bug) stays a 500 with no detail.
/// </summary>
internal sealed class DomainExceptionFilter(ProblemDetailsFactory problems) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var status = context.Exception switch
        {
            ArgumentNullException => (int?)null,
            ArgumentException => StatusCodes.Status400BadRequest,
            CaseRuleException => StatusCodes.Status409Conflict,
            ConcurrencyConflictException => StatusCodes.Status412PreconditionFailed,
            _ => null,
        };
        if (status is null)
        {
            return;
        }

        var message = context.Exception is ArgumentException argument && argument.ParamName is { } name
            ? argument.Message.Replace($" (Parameter '{name}')", string.Empty, StringComparison.Ordinal)
            : context.Exception.Message;
        var problem = problems.CreateProblemDetails(context.HttpContext, status.Value, title: message);
        context.Result = new ObjectResult(problem) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}
