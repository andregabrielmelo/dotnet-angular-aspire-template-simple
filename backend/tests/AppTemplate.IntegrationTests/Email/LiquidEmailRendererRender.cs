using System.Text.RegularExpressions;
using AppTemplate.Core.Interfaces;
using AppTemplate.Infrastructure.Email;
using AppTemplate.Infrastructure.Email.Templates;
using AppTemplate.Infrastructure.Email.Templates.EmailConfirmation;
using AppTemplate.Infrastructure.Email.Templates.PasswordReset;
using AppTemplate.IntegrationTests.Data;
using AppTemplate.UseCases.Interfaces;
using Fluid;

namespace AppTemplate.IntegrationTests.Email;

/// <summary>
/// The emails as <see cref="LiquidEmailRenderer"/> renders them from their Liquid templates: each
/// one's subject, bodies and link to the web app, with codes in the fragment only, every value
/// HTML-encoded in the HTML part, and a template for every email (ADR 029).
/// </summary>
public partial class LiquidEmailRendererRender(PostgresDatabaseFixture database)
    : BaseEfRepoTestFixture(database)
{
    private const string To = "bea@example.com";

    private Task<RenderedEmail> RenderAsync<TEmail>(TEmail email)
        where TEmail : IEmail =>
        Services.GetRequiredService<LiquidEmailRenderer>().RenderAsync(email);

    /// <summary>The one link to the web app in the plain-text part.</summary>
    private static Uri LinkIn(RenderedEmail email) =>
        new(
            email
                .Text.Split(['\n', '\r', ' '])
                .Single(word =>
                    word.StartsWith(PostgresDatabaseFixture.ClientUrl, StringComparison.Ordinal)
                )
        );

    [Fact]
    public async Task LinksTheConfirmationToConfirmEmailWithTheUserAndCodeInTheFragment()
    {
        var rendered = await RenderAsync(new EmailConfirmationEmail(To, UserId.From(42), "c0de_-"));

        rendered.Subject.ShouldBe("Confirm your email");
        rendered.Text.ShouldStartWith("Welcome! Confirm your email address");
        LinkIn(rendered)
            .ToString()
            .ShouldBe(
                $"{PostgresDatabaseFixture.ClientUrl}/auth/confirm-email#userId=42&code=c0de_-"
            );
        rendered.Html.ShouldContain(
            $"href=\"{PostgresDatabaseFixture.ClientUrl}/auth/confirm-email#userId=42&amp;code=c0de_-\"",
            Case.Sensitive
        );
        rendered.Html.ShouldContain("Confirm email</a>", Case.Sensitive);
    }

    [Fact]
    public async Task LinksThePasswordResetToResetPasswordWithTheEmailAndCodeInTheFragment()
    {
        var rendered = await RenderAsync(new PasswordResetEmail(To, "c0de"));

        rendered.Subject.ShouldBe("Reset your password");
        var link = LinkIn(rendered);
        link.GetLeftPart(UriPartial.Path)
            .ShouldBe($"{PostgresDatabaseFixture.ClientUrl}/auth/reset-password");
        link.Query.ShouldBeEmpty();
        Uri.UnescapeDataString(link.Fragment).ShouldBe($"#email={To}&code=c0de");
        rendered.Html.ShouldContain("Choose a new password</a>", Case.Sensitive);
    }

    [Fact]
    public async Task WrapsTheHtmlInTheLayoutTitledWithTheSubject()
    {
        var rendered = await RenderAsync(new PasswordResetEmail(To, "c0de"));

        var html = rendered.Html;
        html.ShouldStartWith("<!doctype html>");
        html.ShouldContain("<title>Reset your password</title>", Case.Sensitive);
        // The body enters the layout as markup, not as encoded text.
        html.ShouldContain("<h1 style=", Case.Sensitive);
    }

    [Fact]
    public async Task EncodesEveryValueInTheHtmlButNotInTheText()
    {
        // A stand-in template whose link carries markup and accented letters, as a value built
        // from user input would.
        var rendered = await RendererWithLink(
                "https://app.test/<script>alert(1)</script>?q=café&x=1"
            )
            .RenderAsync(new PasswordResetEmail(To, "c0de"));

        rendered.Html.ShouldNotContain("<script>", Case.Insensitive);
        rendered.Html.ShouldContain("&lt;script&gt;alert(1)&lt;/script&gt;", Case.Sensitive);
        rendered.Html.ShouldContain("café&amp;x=1", Case.Sensitive);
        rendered.Text.ShouldContain("https://app.test/<script>alert(1)</script>?q=café&x=1");
    }

    [Fact]
    public void EveryEmailHasARegisteredTemplate()
    {
        var emails = new[]
        {
            typeof(IEmail).Assembly,
            typeof(ICurrentUser).Assembly,
            typeof(LiquidEmailRenderer).Assembly,
        }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .Where(typeof(IEmail).IsAssignableFrom)
            .ToList();

        emails.ShouldNotBeEmpty();
        emails
            .Where(email =>
                Services.GetService(typeof(IEmailTemplate<>).MakeGenericType(email)) is null
            )
            .Select(email => email.Name)
            .ShouldBeEmpty("Register an IEmailTemplate<T> for each email");
    }

    [Fact]
    public void EveryTemplateParsesAndNoneWritesRawValues()
    {
        var assembly = typeof(LiquidEmailRenderer).Assembly;
        var templates = assembly
            .GetManifestResourceNames()
            .Where(name => name.EndsWith(".liquid", StringComparison.Ordinal))
            .ToList();

        templates.ShouldNotBeEmpty();
        var parser = new FluidParser();
        foreach (var name in templates)
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            var source = reader.ReadToEnd();
            parser.TryParse(source, out _, out var error).ShouldBeTrue($"{name}: {error}");
            // Encoding is the renderer's job: raw would let user input write markup.
            RawOutput().IsMatch(source).ShouldBeFalse($"{name} uses raw");
        }
    }

    /// <summary>The real Liquid files, with the reset email's link given as is.</summary>
    private static LiquidEmailRenderer RendererWithLink(string link)
    {
        var template = Substitute.For<IEmailTemplate<PasswordResetEmail>>();
        template.Name.Returns("PasswordReset");
        template
            .Values(Arg.Any<PasswordResetEmail>())
            .Returns(new Dictionary<string, string> { ["link"] = link });
        return new LiquidEmailRenderer(
            new ServiceCollection().AddSingleton(template).BuildServiceProvider()
        );
    }

    [GeneratedRegex(@"\|\s*raw\b|\{%-?\s*raw\b")]
    private static partial Regex RawOutput();
}
