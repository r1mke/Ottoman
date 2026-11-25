using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Ottoman.Application.Common;

namespace Ottoman.Api.Filters;

/// <summary>
/// Every list endpoint takes its search term as a <c>search</c> query value; one filter holds them all to
/// <see cref="SearchText.MaxLength"/>, so no endpoint can forget it.
/// </summary>
public sealed class SearchLengthFilter : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        foreach (var (name, value) in context.ActionArguments)
        {
            if (!string.Equals(name, "search", StringComparison.OrdinalIgnoreCase) || value is not string s) continue;
            if (SearchText.Problem(s) is not { } problem) continue;
            context.Result = new BadRequestObjectResult(new ValidationProblemDetails(
                new Dictionary<string, string[]> { [name] = [problem] })
            {
                Title = "Podaci nisu ispravni.",
                Status = StatusCodes.Status400BadRequest,
            });
            return;
        }
    }

    public void OnActionExecuted(ActionExecutedContext context) { }
}
