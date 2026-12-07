using System.Diagnostics;

namespace ID_Indetails.api.Services.Files.Implementation;

/// <summary>
/// Runs a program installed on the server (ffmpeg, ffprobe) with its arguments as they are: no shell, so nothing in
/// an argument is ever read as a command, and the program is killed when the time is up.
/// </summary>
public static class ToolRunner
{
    /// <summary>The exit code, with what the program wrote: its output when <paramref name="stdout"/>, otherwise the start of its errors.</summary>
    public static async Task<(int Exit, string Output)> RunAsync(
        string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken, bool stdout = false)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{program} didn't start.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        return (process.ExitCode, stdout ? await output : Shorten(await error));
    }

    private static string Shorten(string text) => text.Length > 500 ? text[..500] : text;
}
