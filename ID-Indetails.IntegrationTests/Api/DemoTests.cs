using System.Net;
using ID_Indetails.api.DTO.Response.Demo;
using Microsoft.AspNetCore.Hosting;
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
/// fixtures need.
/// </summary>
public class DemoApiFactory : ApiFactory
{
    public bool MatchDatabase { get; init; } = true;

    public string? EnvironmentName { get; init; }

    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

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
        if (MatchDatabase)
        {
            builder.UseSetting("Demo:DatabaseName", new MySqlConnectionStringBuilder(Database.ConnectionString).Database);
        }
    }
}
