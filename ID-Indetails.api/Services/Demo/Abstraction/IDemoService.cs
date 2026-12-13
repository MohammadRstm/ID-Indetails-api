namespace ID_Indetails.api.Services.Demo.Abstraction;

/// <summary>The demo server's own features (docs/demo.md). Used only when Demo:Enabled is on.</summary>
public interface IDemoService
{
    /// <summary>
    /// The lead's self-playing presentation: a JSON script kept with the lead's files, so each lead brings its own.
    /// Throws <c>NotFoundException</c> when the lead has none.
    /// </summary>
    Task<string> PresentationAsync(CancellationToken cancellationToken = default);
}
