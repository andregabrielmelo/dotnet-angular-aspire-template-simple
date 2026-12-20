using AppTemplate.AppHost.Extensions;
using Aspire.Hosting.EntityFrameworkCore;
using Aspire.Hosting.Yarp;
using Aspire.Hosting.Yarp.Transforms;

var builder = DistributedApplication.CreateBuilder(args);

// The deployment target: `aspire publish` writes a Docker Compose file (ADR 033).
var compose = builder.AddDockerComposeEnvironment("compose");

// Postgres, with a persistent data volume, and the application's database
var postgres = builder
    .AddPostgres("postgres")
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent);

var applicationDatabase = postgres.AddDatabase("apptemplate");

// Redis: HybridCache's distributed (L2) cache, shared by every API instance so cache entries and
// invalidations reach all of them (ADR 017). Persistent, with a data volume, so the container and
// its entries outlive an AppHost run; Redis Insight (its own resource) browses the keys.
var cache = builder
    .AddRedis("cache")
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent)
    .WithRedisInsight();

// Signs the bearer tokens (ADR 018), a secret the API always requires. Generated locally; on a
// server, JWT_SIGNING_KEY in .env (`aspire do prepare-compose` generates one when it's empty).
// Keep it: changing it ends every token issued.
var jwtSigningKey = builder.AddParameter(
    "jwt-signing-key",
    new GenerateParameterDefault { MinLength = 44, Special = false },
    secret: true
);

// The API, HTTPS only (its "https" launch profile), added by path, so the AppHost references no
// project.
//
// What the AppHost passes the API is only what depends on this composition: connection strings
// (WithReference), the Angular app's address and the SMTP server (WithEnvironment, below), and
// when publishing the deployment's values (AddParameter). Everything else, development defaults
// included (the sender address, loopback as a known proxy), is the API's own configuration, in
// AppTemplate.Web/appsettings.Development.json.
var api = builder.AddDotnetProject("web", "../AppTemplate.Web/AppTemplate.Web.csproj");

api.WithEnvironment("ASPNETCORE_ENVIRONMENT", builder.Environment.EnvironmentName)
    .WithEnvironment("Authentication__Jwt__SigningKey", jwtSigningKey)
    .WithReference(applicationDatabase)
    .WithReference(cache)
    .WaitFor(cache);

// Applies the EF Core migrations, then exits: a migration bundle in a container, which the API
// waits for in the Compose file (ADR 034). Publish mode only, for now: up to Aspire 17.0.2 an API
// that waits for its EF migrations resource starts without its reference-derived environment (its
// connection strings, Mailpit's host and port) and fails at startup (microsoft/aspire#18860, fixed
// by microsoft/aspire#20198, planned for 17.1), so locally the API migrates the database itself.
// Declared here, before the Angular app, because the Compose file lists services in declaration
// order, and deploy/server/deploy.sh refuses a release whose Compose file differs from the
// server's.
IResourceBuilder<EFMigrationResource>? migrations = null;
if (!builder.ExecutionContext.IsRunMode)
{
    migrations = api.AddEFMigrations("migrations")
        .WithMigrationsProject("../AppTemplate.Infrastructure/AppTemplate.Infrastructure.csproj")
        .WithReference(applicationDatabase)
        .WaitFor(applicationDatabase)
        .RunDatabaseUpdateOnStart()
        // The default image falls back to .NET 10's runtime; the projects target .NET 11.
        .PublishAsMigrationBundle(
            publishContainer: true,
            baseImage: "mcr.microsoft.com/dotnet/aspnet:11.0"
        )
        .PublishAsDockerComposeService((_, service) => service.Restart = "no");

    // In Compose, `depends_on: condition: service_completed_successfully`: WaitFor would only
    // wait for the bundle to start.
    api.WaitForCompletion(migrations);
}

// The Angular app
var frontend = builder
    .AddJavaScriptApp("angular", "../../../frontend", runScriptName: "start")
    .WithNpm(installCommand: "ci");

if (builder.ExecutionContext.IsRunMode)
{
    // A development SMTP catcher: its web UI shows every email the API sends.
    var mailpit = builder.AddMailPit("mailpit", httpPort: 8025, smtpPort: 1025);
    var smtp = mailpit.GetEndpoint("smtp");

    // Locally the API migrates the database itself on startup, as it does in Development
    // (DatabaseConfigurations.StartDatabase), until an Aspire release fixes the migrations
    // resource in run mode.
    api.WaitFor(applicationDatabase);

    // Readiness (Postgres reachable): resources that WaitFor(api) start only once it's ready.
    // Account emails (confirmation, password reset) link to the Angular app's pages.
    api.WithHttpHealthCheck("/health", endpointName: "https")
        .WithEnvironment("WebApp__Url", frontend.GetEndpoint("https"))
        .WithEnvironment("Mailserver__Hostname", smtp.Property(EndpointProperty.Host))
        .WithEnvironment("Mailserver__Port", smtp.Property(EndpointProperty.Port))
        .WaitFor(mailpit);

    // The Angular dev server is the browser's single origin: its proxy (frontend/proxy.conf.mjs)
    // forwards /api to the API, found through the services__web__https__0 variable that
    // WithReference(api) sets. When deployed, the gateway does.
    frontend.WithReference(api).WaitFor(api).WithDevelopmentCertificate();
}
else
{
#pragma warning disable ASPIRECOMPUTE003, ASPIREPIPELINES003 // Aspire's registry and image tag APIs are experimental.
    // The registry's endpoint (Parameters:registry-endpoint, e.g. ghcr.io)
    var registryEndpoint = builder.AddParameter("registry-endpoint");

    // The registry's repository (Parameters:registry-repository, e.g. <owner>/<repository>)
    var registryRepository = builder.AddParameter("registry-repository");

    // The registry to push the images to, and the repository to push them under.
    var registry = builder.AddContainerRegistry(
        "container-registry",
        registryEndpoint,
        registryRepository
    );

    // The image tag to push the images under (Deployment:ImageTag, the Git commit SHA), so each
    // release can be rolled back. Required: no fallback to "latest".
    var imageTag = builder.Configuration["Deployment:ImageTag"];
    if (string.IsNullOrWhiteSpace(imageTag))
    {
        throw new InvalidOperationException(
            "Missing configuration 'Deployment:ImageTag'. Set Deployment__ImageTag to the Git commit SHA."
        );
    }

    // The Compose network's subnet (COMPOSE_SUBNET), and the one network the API takes
    // X-Forwarded-For, -Proto and -Prefix from: the gateway reaches it from there, and the host's
    // reverse proxy reaches the gateway from that network's gateway address (Docker's port
    // mapping). Without it the API sees every request as plain HTTP from the gateway, so
    // antiforgery refuses to issue tokens and every client shares one rate-limit partition.
    var composeSubnet = builder.AddParameter("compose-subnet");

    // The Compose file reads the parameter from .env, where Aspire names it COMPOSE_SUBNET: a
    // Compose variable can't have a hyphen (`$compose-subnet` would be `$compose`, then "-subnet").
    const string NetworkName = "aspire";
    var subnetVariable = composeSubnet.Resource.Name.ToUpperInvariant().Replace('-', '_');
    compose.ConfigureComposeFile(file =>
    {
        if (!file.Networks.TryGetValue(NetworkName, out var network))
        {
            throw new InvalidOperationException(
                $"The Compose file has no '{NetworkName}' network."
            );
        }

        network.Ipam = new() { Config = [new() { ["subnet"] = $"${{{subnetVariable}}}" }] };
    });

    migrations!.WithContainerRegistry(registry).WithRemoteImageTag(imageTag);

    // The SMTP server the API's emails (IEmailSender) go to, and their sender: the deployment's
    // values, as parameters. With a login (a provider such as Resend: smtp.resend.com, 465,
    // SslOnConnect, user name "resend", an API key as the password), Security must be
    // SslOnConnect or StartTls, which the API checks at startup; without one, leave the user name
    // and password empty.
    api.WithEnvironment("Mailserver__Hostname", builder.AddParameter("mailserver-hostname"))
        .WithEnvironment("Mailserver__Port", builder.AddParameter("mailserver-port"))
        .WithEnvironment("Mailserver__FromAddress", builder.AddParameter("mailserver-from-address"))
        .WithEnvironment("Mailserver__Security", builder.AddParameter("mailserver-security"))
        .WithEnvironment("Mailserver__Username", builder.AddParameter("mailserver-username"))
        .WithEnvironment(
            "Mailserver__Password",
            builder.AddParameter("mailserver-password", secret: true)
        )
        .WithEnvironment("WebApp__Url", builder.AddParameter("webapp-url"))
        .WithEnvironment("ForwardedHeaders__KnownNetworks__0", composeSubnet)
        .WithContainerRegistry(registry)
        .WithRemoteImageTag(imageTag)
        .PublishAsDockerComposeService(
            (_, service) =>
                // Aspire's flag adds a second forwarded-headers middleware that trusts every peer;
                // the API's own (ForwardedHeaders settings) is the one that decides whom to trust.
                service.Environment.Remove("ASPNETCORE_FORWARDEDHEADERS_ENABLED")
        );

    // The production build, served by a small static-site container. The gateway routes /api to
    // the API itself, so the site proxies nothing.
    frontend
        .PublishAsStaticWebsite(options => options.OutputPath = "dist/frontend/browser")
        // The lock file is npm 12's: the default node:22 image's npm 10 refuses it in `npm ci`.
        .WithDockerfileBaseImage(buildImage: "node:24-slim")
        // The endpoint PublishAsStaticWebsite declares comes out as tcp, and publishing fails
        // ("Cannot find a http or https endpoint"). Aspire still chooses the port (5000).
        .WithEndpoint("http", endpoint => endpoint.UriScheme = "http")
        .WithContainerRegistry(registry)
        .WithRemoteImageTag(imageTag);

    // Behind the host's reverse proxy (nginx, deploy/nginx/), which terminates TLS: plain HTTP on
    // the host's 127.0.0.1:8080 only. The routes and the security headers stay here. Proxying the
    // app too, rather than serving its files here, puts the headers on index.html: YARP's
    // transforms reach only proxied responses. The order makes the API reference win over /api,
    // /api win over the app, and only extensionless paths (the app's routes) fall back to
    // index.html, so a missing file stays a 404.
    builder
        .AddYarp("gateway")
        .PublishOnLoopback(hostPort: 8080)
        .WithConfiguration(yarp =>
        {
            // Scalar's page runs an inline script, which the app's CSP blocks.
            yarp.AddRoute("/api/scalar/{**catch-all}", api)
                .WithApiForwarding()
                .WithSecurityHeaders(GatewayExtensions.ApiReferenceContentSecurityPolicy)
                .WithOrder(0);
            yarp.AddRoute("/api/{**catch-all}", api)
                .WithApiForwarding()
                .WithSecurityHeaders()
                .WithOrder(1);
            yarp.AddRoute("/{**path:nonfile}", frontend)
                .WithTransformPathSet("/index.html")
                .WithSecurityHeaders()
                .WithOrder(2);
            yarp.AddRoute("/{**catch-all}", frontend).WithSecurityHeaders().WithOrder(3);
        });
#pragma warning restore ASPIRECOMPUTE003, ASPIREPIPELINES003
}

builder.Build().Run();
