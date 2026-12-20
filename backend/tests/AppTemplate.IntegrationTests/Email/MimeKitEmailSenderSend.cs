using System.Text.Json;
using AppTemplate.Infrastructure.Email;
using AppTemplate.Infrastructure.Email.Templates;
using AppTemplate.Infrastructure.Email.Templates.PasswordReset;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using MailKit.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AppTemplate.IntegrationTests.Email;

/// <summary>
/// The SMTP sender against a real Mailpit (Testcontainers): mail goes through without a login,
/// and with one, secured as startup validation requires (<c>Mailserver:Security</c> SslOnConnect
/// or StartTls, <c>OptionsValidationAtStartup</c>), it refuses to send the password where the
/// server offers no TLS. An HTML body goes with its plain-text alternative, and a templated email
/// goes rendered, from <c>Mailserver:FromAddress</c>.
/// </summary>
[Trait(TestCategories.Name, TestCategories.RequiresDocker)]
public class MimeKitEmailSenderSend
{
    private const string MailpitImage = "docker.io/axllent/mailpit:v1.31.2";
    private const int SmtpPort = 1025;
    private const int HttpPort = 8025;

    [Fact]
    public async Task DeliversWithoutALogin()
    {
        await using var mailpit = await StartMailpitAsync();
        var sender = SenderFor(mailpit, username: null, password: null, SecureSocketOptions.Auto);

        await sender.SendAsync(
            "bea@example.com",
            "noreply@app.test",
            "Hello",
            "Body",
            null,
            TestContext.Current.CancellationToken
        );

        (await SubjectsInAsync(mailpit)).ShouldBe(["Hello"]);
    }

    [Fact]
    public async Task SendsTheHtmlBodyWithThePlainTextAlternative()
    {
        await using var mailpit = await StartMailpitAsync();
        var sender = SenderFor(mailpit, username: null, password: null, SecureSocketOptions.Auto);

        await sender.SendAsync(
            "bea@example.com",
            "noreply@app.test",
            "Hello",
            "Plain body",
            "<p>HTML body</p>",
            TestContext.Current.CancellationToken
        );

        using var http = MailpitApi(mailpit);
        var message = await http.GetFromJsonAsync<JsonElement>(
            "/api/v1/message/latest",
            TestContext.Current.CancellationToken
        );
        message.GetProperty("Text").GetString()!.Trim().ShouldBe("Plain body");
        message.GetProperty("HTML").GetString()!.ShouldContain("<p>HTML body</p>");
    }

    [Fact]
    public async Task SendsATemplatedEmailRenderedFromTheFromAddress()
    {
        await using var mailpit = await StartMailpitAsync();
        var sender = SenderFor(mailpit, username: null, password: null, SecureSocketOptions.Auto);

        await sender.SendAsync(
            new PasswordResetEmail("bea@example.com", "c0de"),
            TestContext.Current.CancellationToken
        );

        using var http = MailpitApi(mailpit);
        var message = await http.GetFromJsonAsync<JsonElement>(
            "/api/v1/message/latest",
            TestContext.Current.CancellationToken
        );
        message.GetProperty("Subject").GetString().ShouldBe("Reset your password");
        message.GetProperty("From").GetProperty("Address").GetString().ShouldBe("noreply@app.test");
        message
            .GetProperty("Text")
            .GetString()!
            .ShouldContain("https://app.test/auth/reset-password#code=c0de");
        message.GetProperty("HTML").GetString()!.ShouldContain("Choose a new password</a>");
    }

    [Fact]
    public async Task NeverSendsThePasswordWithoutTls()
    {
        // Mailpit asks for a login and offers no TLS, as a stripped STARTTLS would look.
        await using var mailpit = await StartMailpitAsync(
            ("MP_SMTP_AUTH", "resend:re_test"),
            ("MP_SMTP_AUTH_ALLOW_INSECURE", "true")
        );
        var sender = SenderFor(
            mailpit,
            username: "resend",
            password: "re_test",
            SecureSocketOptions.StartTls
        );

        await Should.ThrowAsync<NotSupportedException>(() =>
            sender.SendAsync(
                "bea@example.com",
                "noreply@app.test",
                "Hello",
                "Body",
                null,
                TestContext.Current.CancellationToken
            )
        );

        (await SubjectsInAsync(mailpit)).ShouldBeEmpty();
    }

    private static async Task<IContainer> StartMailpitAsync(
        params (string Name, string Value)[] environment
    )
    {
        var builder = new ContainerBuilder(MailpitImage)
            .WithPortBinding(SmtpPort, assignRandomHostPort: true)
            .WithPortBinding(HttpPort, assignRandomHostPort: true)
            .WithWaitStrategy(
                Wait.ForUnixContainer()
                    .UntilHttpRequestIsSucceeded(request =>
                        request.ForPath("/livez").ForPort(HttpPort)
                    )
            );
        foreach (var (name, value) in environment)
        {
            builder = builder.WithEnvironment(name, value);
        }
        var container = builder.Build();
        await container.StartAsync(TestContext.Current.CancellationToken);
        return container;
    }

    private static MimeKitEmailSender SenderFor(
        IContainer mailpit,
        string? username,
        string? password,
        SecureSocketOptions security
    ) =>
        new(
            NullLogger<MimeKitEmailSender>.Instance,
            Options.Create(
                new MailserverConfiguration
                {
                    Hostname = mailpit.Hostname,
                    Port = mailpit.GetMappedPublicPort(SmtpPort),
                    FromAddress = "noreply@app.test",
                    Username = username,
                    Password = password,
                    Security = security,
                }
            ),
            ResetRenderer()
        );

    /// <summary>The real Liquid files, with the reset link built by a stand-in template.</summary>
    private static LiquidEmailRenderer ResetRenderer()
    {
        var template = Substitute.For<IEmailTemplate<PasswordResetEmail>>();
        template.Name.Returns("PasswordReset");
        template
            .Values(Arg.Any<PasswordResetEmail>())
            .Returns(call => new Dictionary<string, string>
            {
                ["link"] =
                    $"https://app.test/auth/reset-password#code={call.Arg<PasswordResetEmail>().Code}",
            });
        return new LiquidEmailRenderer(
            new ServiceCollection().AddSingleton(template).BuildServiceProvider()
        );
    }

    private static HttpClient MailpitApi(IContainer mailpit) =>
        new()
        {
            BaseAddress = new Uri(
                $"http://{mailpit.Hostname}:{mailpit.GetMappedPublicPort(HttpPort)}"
            ),
        };

    private static async Task<IReadOnlyList<string>> SubjectsInAsync(IContainer mailpit)
    {
        using var http = MailpitApi(mailpit);
        var page = await http.GetFromJsonAsync<JsonElement>(
            "/api/v1/messages",
            TestContext.Current.CancellationToken
        );
        return
        [
            .. page.GetProperty("messages")
                .EnumerateArray()
                .Select(message => message.GetProperty("Subject").GetString() ?? string.Empty),
        ];
    }
}
