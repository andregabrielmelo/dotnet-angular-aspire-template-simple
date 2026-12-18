using System.Text.Json;
using AppTemplate.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Redakas.SharedKernel;

namespace AppTemplate.FunctionalTests.Middleware;

/// <summary>
/// A business rule an aggregate refused is answered as problem details (ADR 022): 409, with the
/// exception's message as the detail. Any other exception stays a 500.
/// </summary>
[Trait(TestCategories.Name, TestCategories.RequiresDocker)]
public class DomainExceptionMiddlewareInvoke(CustomWebApplicationFactory<Program> factory)
    : IClassFixture<CustomWebApplicationFactory<Program>>
{
    [Fact]
    public async Task AnswersARefusedRuleWithConflictProblemDetails()
    {
        var context = NewContext();
        var middleware = new DomainExceptionMiddleware(_ => throw new RuleRefusedException());

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        var problem = await ReadProblem(context);
        problem.GetProperty("status").GetInt32().ShouldBe(409);
        problem.GetProperty("detail").GetString().ShouldBe(RuleRefusedException.DefaultMessage);
    }

    [Fact]
    public async Task LetsAnyOtherExceptionThrough()
    {
        var context = NewContext();
        var middleware = new DomainExceptionMiddleware(_ =>
            throw new InvalidOperationException("not a rule")
        );

        await Should.ThrowAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));
    }

    private static async Task<JsonElement> ReadProblem(DefaultHttpContext context)
    {
        context.Response.Body.Position = 0;
        return await JsonSerializer.DeserializeAsync<JsonElement>(
            context.Response.Body,
            cancellationToken: TestContext.Current.CancellationToken
        );
    }

    private DefaultHttpContext NewContext() =>
        new() { RequestServices = factory.Services, Response = { Body = new MemoryStream() } };

    // A rule of the kind an aggregate throws: one sealed exception per rule.
    private sealed class RuleRefusedException : DomainException
    {
        public const string DefaultMessage = "A list can't have more than 500 items.";

        public RuleRefusedException()
            : base(DefaultMessage) { }
    }
}
