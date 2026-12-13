using System.Net;
using ID_Indetails.api.Business.Demo;
using ID_Indetails.api.DTO.Response.Demo;
using ID_Indetails.api.Services.Demo.Abstraction;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// The public demo server's switch (docs/demo.md): off everywhere by default, so production has none of the demo; on, only
/// against the demo's own database.
/// </summary>
public class DemoTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public Task The_test_host_is_not_the_demo()
        => ShouldBeAbsentAsync(api.CreateApiClient());

    [Fact]
    public async Task Production_is_not_the_demo()
    {
        var production = new ProductionApiFactory(ProductionApiFactory.Valid);
        await production.InitializeAsync();
        try
        {
            await ShouldBeAbsentAsync(production.CreateApiClient());
        }
        finally
        {
            await production.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_demo_says_so_without_a_sign_in()
    {
        var demo = new DemoApiFactory();
        await demo.InitializeAsync();
        try
        {
            var response = await demo.CreateApiClient().GetAsync("/api/demo");
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.ReadAsync<DemoStatusResponse>()).Enabled.ShouldBeTrue();
        }
        finally
        {
            await demo.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_demo_refuses_to_start_on_any_other_database()
    {
        // the test database isn't named id_indetails_demo
        var demo = new DemoApiFactory { MatchDatabase = false };
        await demo.InitializeAsync();
        try
        {
            Should.Throw<OptionsValidationException>(() => demo.CreateApiClient());
        }
        finally
        {
            await demo.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_demo_server_starts_with_files_on_disk_and_mail_to_Mailpit()
    {
        // production's settings, as the demo's compose files give them: the local store, Mailpit, no R2
        var settings = new Dictionary<string, string>(ProductionApiFactory.Valid)
        {
            ["ContentStore:Provider"] = "Local",
            ["Email:Host"] = "mailpit",
            ["Email:Port"] = "1025",
            ["Email:UseStartTls"] = "false",
        };
        foreach (var key in settings.Keys.Where(k => k.StartsWith("ContentStore:R2:", StringComparison.Ordinal)).ToList())
        {
            settings.Remove(key);
        }

        var demo = new DemoApiFactory { EnvironmentName = "Production", Settings = settings };
        await demo.InitializeAsync();
        try
        {
            (await demo.CreateApiClient().GetAsync("/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await demo.CreateApiClient().GetAsync("/api/demo")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await demo.DisposeAsync();
        }
    }

    private static async Task ShouldBeAbsentAsync(HttpClient client)
    {
        var unknown = (await client.GetAsync("/api/no-such-address")).StatusCode;
        unknown.ShouldNotBe(HttpStatusCode.OK);
        (await client.GetAsync("/api/demo")).StatusCode.ShouldBe(unknown);
    }
}

/// <summary>
/// The API with Demo:Enabled on. Its database is the test's own, so by default Demo:DatabaseName is set to that name;
/// with <see cref="MatchDatabase"/> false it keeps the demo's default name. One parameterless constructor, as xUnit's class
/// fixtures need. Its clients carry a valid access cookie
/// (<see cref="CreateClientWithoutAccess"/> doesn't), and the new access codes it would email land in <see cref="AccessCodes"/>.
/// </summary>
public class DemoApiFactory : ApiFactory, IAsyncLifetime
{
    public const string AccessCode = "test-demo-access-code";

    private bool _withAccess = true;

    public bool MatchDatabase { get; init; } = true;

    public string? EnvironmentName { get; init; }

    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    /// <summary>The demo's own state (the access code, the reset's files), deleted with it.</summary>
    public string StateRoot { get; } = Path.Combine(Path.GetTempPath(), $"idi_test_demo_{Guid.NewGuid():N}");

    public CapturingDemoAccessMailer AccessCodes { get; } = new();

    /// <summary>A client of the demo that hasn't entered the access code.</summary>
    public HttpClient CreateClientWithoutAccess()
    {
        _withAccess = false;
        try
        {
            return CreateApiClient();
        }
        finally
        {
            _withAccess = true;
        }
    }

    /// <summary>The access cookie for the code in force: Demo:AccessCode until a new one is used.</summary>
    public static string AccessCookie(string code = AccessCode)
        => $"{DemoAccessRules.CookieName}={DemoAccessRules.Token(DateTimeOffset.UtcNow.AddDays(1), DemoAccessRules.Hash(code), SigningKey)}";

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        if (_withAccess)
        {
            client.DefaultRequestHeaders.Add("Cookie", AccessCookie());
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        if (EnvironmentName is not null)
        {
            builder.UseEnvironment(EnvironmentName);
        }

        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.UseSetting("Demo:Enabled", "true");
        builder.UseSetting("Demo:AccessCode", AccessCode);
        builder.UseSetting("Demo:StatePath", StateRoot);
        builder.UseSetting("RateLimiting:DemoPermitsPerHour", "10000");
        if (MatchDatabase)
        {
            builder.UseSetting("Demo:DatabaseName", new MySqlConnectionStringBuilder(Database.ConnectionString).Database);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDemoAccessMailer>();
            services.AddSingleton<IDemoAccessMailer>(AccessCodes);
        });
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(StateRoot))
        {
            Directory.Delete(StateRoot, recursive: true);
        }
    }
}

/// <summary>The new access codes the demo would have emailed the owner.</summary>
public sealed class CapturingDemoAccessMailer : IDemoAccessMailer
{
    public List<string> Sent { get; } = [];

    public Task SendAsync(string code, CancellationToken cancellationToken = default)
    {
        lock (Sent)
        {
            Sent.Add(code);
        }

        return Task.CompletedTask;
    }
}
