using System.Text.Json;

namespace AppTemplate.FunctionalTests;

/// <summary>The fields a request validation 400 names in its <c>errors</c> map.</summary>
public static class ErrorFields
{
    public static async Task<IReadOnlyList<string>> OfAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(
            TestContext.Current.CancellationToken
        );
        return [.. body.GetProperty("errors").EnumerateObject().Select(field => field.Name)];
    }
}
