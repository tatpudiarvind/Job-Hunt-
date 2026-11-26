using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArvindJobHunter.Worker.Tests;

/// <summary>
/// The Worker answers only a caller on this computer that names this computer and knows the shared secret. Naming
/// the computer matters because a web page can reach a local port through a domain re-pointed at 127.0.0.1.
/// </summary>
public sealed class WorkerHostTests : IClassFixture<WorkerHostTests.WorkerFactory>
{
    private readonly WorkerFactory factory;

    public WorkerHostTests(WorkerFactory factory)
    {
        this.factory = factory;
        factory.CallerAddress = IPAddress.Loopback;
    }

    private HttpClient Client(string host, bool withSecret = true)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Host = host;
        if (withSecret) client.DefaultRequestHeaders.Add("X-Worker-Secret", WorkerFactory.Secret);
        return client;
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("localhost:5310")]
    [InlineData("127.0.0.1:5310")]
    [InlineData("[::1]:5310")]
    public async Task ARequestThatNamesThisComputer_IsAnswered(string host)
    {
        var client = Client(host);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/browser/downloads")).StatusCode);
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("evil.example:5310")]
    [InlineData("localhost.evil.example")]
    [InlineData("192.168.1.20:5310")]
    public async Task ARequestThatNamesAnotherHost_IsRefused_EvenWithTheSecret(string host)
    {
        var client = Client(host);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/browser/downloads")).StatusCode);
    }

    [Fact]
    public async Task WithoutTheSecret_OnlyTheHealthCheckIsAnswered()
    {
        var client = Client("localhost", withSecret: false);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/browser/downloads")).StatusCode);
    }

    [Fact]
    public async Task ACallerOnAnotherComputer_IsRefused_EvenWithTheSecret()
    {
        factory.CallerAddress = IPAddress.Parse("192.168.1.20");
        var client = Client("localhost");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/browser/downloads")).StatusCode);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(";")]
    public async Task WithoutAnyAllowedHost_OnlyThisComputerIsAnswered(string allowedHosts)
    {
        // The setting is there but names no host. The framework would answer every host then.
        using var worker = new WorkerFactory(allowedHosts);
        var named = worker.CreateClient();
        named.DefaultRequestHeaders.Host = "localhost:5310";
        var other = worker.CreateClient();
        other.DefaultRequestHeaders.Host = "evil.example";

        Assert.Equal(HttpStatusCode.OK, (await named.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.GetAsync("/health")).StatusCode);
    }

    public sealed class WorkerFactory : WebApplicationFactory<Program>
    {
        public const string Secret = "0123456789abcdef0123456789abcdef";
        private static readonly string[] Variables = ["Worker__SharedSecret", "Worker__OutputDirectory", "Worker__BrowserDirectory", "Logging__MarkdownFile__Enabled", "AllowedHosts"];
        private readonly string directory = Path.Combine(Path.GetTempPath(), $"ajh-worker-host-tests-{Guid.NewGuid():N}");

        /// <summary>The address the caller connects from. The test server has no network connection to take it from.</summary>
        public IPAddress CallerAddress { get; set; } = IPAddress.Loopback;

        public WorkerFactory() : this(null) { }

        /// <param name="allowedHosts">Replaces the AllowedHosts value of appsettings.json; null leaves it as it is.</param>
        internal WorkerFactory(string? allowedHosts)
        {
            // The Worker reads its settings before the host is built, so they are given as environment variables.
            Environment.SetEnvironmentVariable("Worker__SharedSecret", Secret);
            Environment.SetEnvironmentVariable("Worker__OutputDirectory", Path.Combine(directory, "output"));
            Environment.SetEnvironmentVariable("Worker__BrowserDirectory", Path.Combine(directory, "browser"));
            Environment.SetEnvironmentVariable("Logging__MarkdownFile__Enabled", "false");
            Environment.SetEnvironmentVariable("AllowedHosts", allowedHosts);
            _ = Server;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(new CallerAddressFilter(() => CallerAddress)));

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            foreach (var variable in Variables) Environment.SetEnvironmentVariable(variable, null);
            if (Directory.Exists(directory)) { try { Directory.Delete(directory, true); } catch { /* best effort */ } }
        }

        private sealed class CallerAddressFilter(Func<IPAddress> address) : IStartupFilter
        {
            public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
            {
                app.Use((context, following) =>
                {
                    context.Connection.RemoteIpAddress = address();
                    return following(context);
                });
                next(app);
            };
        }
    }
}
