using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Demo.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Demo.Implementation;

public sealed class DemoService(IOptions<FileStorageOptions> files, IHostEnvironment environment) : IDemoService
{
    /// <summary>Where the presentation is kept, under the uploads folder: it is reset and loaded with the lead's files.</summary>
    public static readonly string PresentationPath = Path.Combine("demo", "presentation.json");

    public async Task<string> PresentationAsync(CancellationToken cancellationToken = default)
    {
        var path = Path.GetFullPath(Path.Combine(environment.ContentRootPath, files.Value.RootPath, PresentationPath));
        if (!File.Exists(path))
        {
            throw new NotFoundException("This demo has no presentation.");
        }

        return await File.ReadAllTextAsync(path, cancellationToken);
    }
}
