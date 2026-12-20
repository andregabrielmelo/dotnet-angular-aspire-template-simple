using AppTemplate.Web.Configurations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AppTemplate.FunctionalTests.Security;

/// <summary>
/// Which peers the API takes <c>X-Forwarded-For</c> and <c>X-Forwarded-Proto</c> from: only the
/// proxies and networks in <c>ForwardedHeaders</c>, and nobody when none is listed. A proxy whose
/// address isn't fixed, such as one on a Docker network, is trusted by its network's subnet.
/// </summary>
public class ForwardedHeadersOptionsSetup
{
    [Fact]
    public void TrustsOnlyTheConfiguredNetwork()
    {
        var options = OptionsFor(new() { ["ForwardedHeaders:KnownNetworks:0"] = "172.30.0.0/24" });

        options.KnownIPNetworks.ShouldBe([System.Net.IPNetwork.Parse("172.30.0.0/24")]);
        options.KnownProxies.ShouldBeEmpty();
        options.ForwardedHeaders.ShouldBe(
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        );
    }

    [Fact]
    public void TrustsOnlyTheConfiguredProxy()
    {
        var options = OptionsFor(new() { ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.4" });

        options.KnownProxies.ShouldBe([IPAddress.Parse("10.0.0.4")]);
        options.KnownIPNetworks.ShouldBeEmpty();
        options.ForwardedHeaders.ShouldBe(
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        );
    }

    [Fact]
    public void ForwardsNothingWithoutAKnownProxyOrNetwork()
    {
        // ASP.NET Core's default trusts loopback; with nothing listed, no peer picks its address.
        var options = OptionsFor([]);

        options.KnownProxies.ShouldBeEmpty();
        options.KnownIPNetworks.ShouldBeEmpty();
        options.ForwardedHeaders.ShouldBe(ForwardedHeaders.None);
    }

    [Fact]
    public async Task TakesTheClientAddressFromAProxyInTheTrustedNetwork()
    {
        var context = await ForwardAsync(
            peer: "172.30.0.3",
            forwardedFor: "198.51.100.7",
            forwardedProto: "https"
        );

        context.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse("198.51.100.7"));
        context.Request.Scheme.ShouldBe("https");
    }

    [Fact]
    public async Task IgnoresTheHeadersFromAPeerOutsideTheTrustedNetwork()
    {
        var context = await ForwardAsync(
            peer: "198.51.100.7",
            forwardedFor: "203.0.113.9",
            forwardedProto: "https"
        );

        context.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse("198.51.100.7"));
        context.Request.Scheme.ShouldBe("http");
    }

    private static async Task<HttpContext> ForwardAsync(
        string peer,
        string forwardedFor,
        string forwardedProto
    )
    {
        var options = OptionsFor(new() { ["ForwardedHeaders:KnownNetworks:0"] = "172.30.0.0/24" });
        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask,
            NullLoggerFactory.Instance,
            Options.Create(options)
        );
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        context.Request.Headers["X-Forwarded-Proto"] = forwardedProto;

        await middleware.Invoke(context);
        return context;
    }

    private static ForwardedHeadersOptions OptionsFor(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var provider = new ServiceCollection()
            .AddSingleton<IHostEnvironment>(
                new HostingEnvironment { EnvironmentName = Environments.Production }
            )
            .AddOptionConfigurations(configuration, NullLogger<Program>.Instance)
            .AddRateLimitingConfigurations(NullLogger<Program>.Instance)
            .BuildServiceProvider();
        return provider.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
    }
}
