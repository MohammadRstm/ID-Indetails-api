using ID_Indetails.api.DTO.Response.Demo;

namespace ID_Indetails.api.Services.Demo.Abstraction;

/// <summary>The demo server's own features (docs/demo.md). Used only when Demo:Enabled is on.</summary>
public interface IDemoService
{
    /// <summary>
    /// The lead's self-playing presentation: a JSON script kept with the lead's files, so each lead brings its own.
    /// Throws <c>NotFoundException</c> when the lead has none.
    /// </summary>
    Task<string> PresentationAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks the reset container to put back the lead's clean data and files (docs/demo.md, "Reset"). Asking again while
    /// one waits or runs changes nothing.
    /// </summary>
    Task<DemoResetResponse> RequestResetAsync(CancellationToken cancellationToken = default);

    /// <summary>Where the last reset stands, as the reset container writes it.</summary>
    Task<DemoResetResponse> ResetStatusAsync(CancellationToken cancellationToken = default);
}
