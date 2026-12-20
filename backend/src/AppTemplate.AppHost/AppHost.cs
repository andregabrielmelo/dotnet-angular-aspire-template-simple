using Microsoft.Extensions.Hosting;

var builder = DistributedApplication.CreateBuilder(args);

// Add Postgre SQL Server container
var postgres = builder
    .AddPostgres("postgres")
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent);

// Add the database
var applicationDatabase = postgres.AddDatabase("apptemplate");

// Redis: HybridCache's distributed (L2) cache, shared by every API instance so cache entries and
// invalidations reach all of them (ADR 017). Persistent, with a data volume, so the container and
// its entries outlive an AppHost run; Redis Insight (its own resource) browses the keys.
var cache = builder
    .AddRedis("cache")
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent)
    .WithRedisInsight();

// The API project, linked to the database and the cache. HTTPS only (its "https" launch profile),
// with the ASP.NET Core development certificate (ADR 016).
//
// What the AppHost passes the API is only what depends on this composition: connection strings
// (WithReference), the Angular app's address and the SMTP server (WithEnvironment, below), and
// outside Development the deployment's values (AddParameter). Everything else, development defaults
// included (the sender address, loopback as a known proxy), is the API's own configuration, in
// AppTemplate.Web/appsettings.Development.json.
//
// AddDotnetProject adds the API by path (its only launch profile is "https"), so the AppHost
// references no project.
// Signs the bearer tokens (ADR 018), a secret the API always requires. Generated when none is
// set, so running locally needs no setup; a deployment sets its own (Parameters:jwt-signing-key,
// or the environment), and keeps it, since changing it ends every token issued.
var jwtSigningKey = builder.AddParameter(
    "jwt-signing-key",
    new GenerateParameterDefault { MinLength = 44, Special = false },
    secret: true
);

var api = builder
    .AddDotnetProject("web", "../AppTemplate.Web/AppTemplate.Web.csproj")
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", builder.Environment.EnvironmentName)
    .WithEnvironment("Authentication__Jwt__SigningKey", jwtSigningKey)
    .WithReference(applicationDatabase)
    .WaitFor(applicationDatabase)
    .WithReference(cache)
    .WaitFor(cache)
    // Readiness (Postgres reachable): resources that WaitFor(api) start only once it's ready.
    .WithHttpHealthCheck("/health", endpointName: "https");

// The Angular dev server is the browser's single origin: its proxy (frontend/proxy.conf.mjs)
// forwards /api to the Web API, found through the services__web__https__0 variable that
// WithReference(api) sets. Same origin, so there is no CORS. Both legs are HTTPS: ng serve gets
// the development certificate's files as arguments, and Node trusts the certificate when the
// proxy connects to the API (ADR 016).
#pragma warning disable ASPIRECERTIFICATES001 // Aspire's HTTPS certificate APIs are experimental.
var frontend = builder
    .AddJavaScriptApp("angular", "../../../frontend", runScriptName: "start")
    .WithNpm(installCommand: "ci")
    .WithHttpsEndpoint(env: "PORT")
    .WithHttpsDeveloperCertificate()
    .WithHttpsCertificateConfiguration(context =>
    {
        // npm's separator: without it, npm takes --ssl* as its own options and ng serve only
        // gets the bare file paths. Aspire adds it only for its own run-script arguments.
        context.Arguments.Add("--");
        context.Arguments.Add("--ssl");
        context.Arguments.Add("--ssl-cert");
        context.Arguments.Add(context.CertificatePath);
        context.Arguments.Add("--ssl-key");
        context.Arguments.Add(context.KeyPath);
        return Task.CompletedTask;
    })
    .WithDeveloperCertificateTrust(true)
    .WithHttpHealthCheck("/", endpointName: "https")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints()
    .PublishAsDockerFile();
#pragma warning restore ASPIRECERTIFICATES001

// Account emails (confirmation, password reset) link to the Angular app's pages.
api.WithEnvironment("WebApp__Url", frontend.GetEndpoint("https"));

if (builder.Environment.IsDevelopment())
{
    // Development SMTP catcher: the API's emails (IEmailSender, such as the welcome email) go
    // here, and can be read in Mailpit's web UI (the "mailpit" resource's http endpoint).
    var mailpit = builder.AddMailPit("mailpit", httpPort: 8025, smtpPort: 1025);

    var smtp = mailpit.GetEndpoint("smtp");
    api.WithEnvironment("Mailserver__Hostname", smtp.Property(EndpointProperty.Host))
        .WithEnvironment("Mailserver__Port", smtp.Property(EndpointProperty.Port))
        .WaitFor(mailpit);
}
else
{
    // The SMTP server the API's emails (IEmailSender) go to, and their sender: the deployment's
    // values, as parameters (Parameters:mailserver-hostname, ... in configuration, or environment
    // variables). With a login (a provider such as Resend: smtp.resend.com, 465, SslOnConnect,
    // user name "resend", an API key as the password), Security must be SslOnConnect or StartTls,
    // which the API checks at startup; without one, leave the user name and password empty.
    api.WithEnvironment("Mailserver__Hostname", builder.AddParameter("mailserver-hostname"))
        .WithEnvironment("Mailserver__Port", builder.AddParameter("mailserver-port"))
        .WithEnvironment("Mailserver__FromAddress", builder.AddParameter("mailserver-from-address"))
        .WithEnvironment("Mailserver__Security", builder.AddParameter("mailserver-security"))
        .WithEnvironment("Mailserver__Username", builder.AddParameter("mailserver-username"))
        .WithEnvironment(
            "Mailserver__Password",
            builder.AddParameter("mailserver-password", secret: true)
        );
}

builder.Build().Run();
