using Redakas.SharedKernel;

namespace AppTemplate.Web.Middleware;

/// <summary>
/// Answers a business rule an aggregate refused (a <see cref="DomainException"/>, ADR 022) with
/// problem details shaped like every other refusal: 409 Conflict. The exception's message is
/// written for the user and becomes the <c>detail</c>. It's an expected outcome, so nothing is
/// logged; anything else goes on to the exception handler and is a 500. An exception that names
/// something not in the aggregate (an item that isn't in the list, say) is a 404: list its type
/// here and answer it with <c>Result.NotFound(exception.Message)</c>.
/// </summary>
public sealed class DomainExceptionMiddleware(RequestDelegate next)
{
    private readonly RequestDelegate _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            await _next(context);
        }
        catch (DomainException exception) when (!context.Response.HasStarted)
        {
            await Result.Conflict(exception.Message).ToProblem().ExecuteAsync(context);
        }
    }
}
