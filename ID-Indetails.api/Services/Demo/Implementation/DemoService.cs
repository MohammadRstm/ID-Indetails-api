using System.Text.Json;
using ID_Indetails.api.Business.Demo;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.DTO.Response.Demo;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Demo.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Demo.Implementation;

public sealed class DemoService(
    IOptions<FileStorageOptions> files,
    IOptions<DemoOptions> demo,
    IHostEnvironment environment,
    IClock clock,
    ILogger<DemoService> logger) : IDemoService
{
    /// <summary>Where the presentation is kept, under the uploads folder: it is reset and loaded with the lead's files.</summary>
    public static readonly string PresentationPath = Path.Combine("demo", "presentation.json");

    private string StateFile(string name) => Path.GetFullPath(Path.Combine(environment.ContentRootPath, demo.Value.StatePath, name));

    public async Task<string> PresentationAsync(CancellationToken cancellationToken = default)
    {
        var path = Path.GetFullPath(Path.Combine(environment.ContentRootPath, files.Value.RootPath, PresentationPath));
        if (!File.Exists(path))
        {
            throw new NotFoundException("This demo has no presentation.");
        }

        return await File.ReadAllTextAsync(path, cancellationToken);
    }

    public async Task<DemoResetResponse> RequestResetAsync(CancellationToken cancellationToken = default)
    {
        var status = await ResetStatusAsync(cancellationToken);
        if (status.State is DemoResetRules.Queued or DemoResetRules.Running)
        {
            return status;
        }

        var request = StateFile(DemoResetRules.RequestFile);
        Directory.CreateDirectory(Path.GetDirectoryName(request)!);
        await File.WriteAllTextAsync(request, clock.UtcNow.ToString("O"), cancellationToken);
        logger.LogWarning("A reset of the demo's data was asked for.");
        return new DemoResetResponse(DemoResetRules.Queued, null);
    }

    public async Task<DemoResetResponse> ResetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (File.Exists(StateFile(DemoResetRules.RequestFile)))
        {
            return new DemoResetResponse(DemoResetRules.Queued, null);
        }

        var path = StateFile(DemoResetRules.StatusFile);
        if (!File.Exists(path))
        {
            return new DemoResetResponse(DemoResetRules.Idle, null);
        }

        try
        {
            var written = JsonSerializer.Deserialize<DemoResetRules.Written>(await File.ReadAllTextAsync(path, cancellationToken), DemoResetRules.Json);
            return DemoResetRules.Read(written);
        }
        catch (JsonException)
        {
            // half written: the container is writing it this instant
            return new DemoResetResponse(DemoResetRules.Running, null);
        }
    }
}
