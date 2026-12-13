using System.Text.Json;
using ID_Indetails.api.Business.Demo;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Demo.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Demo.Implementation;

/// <summary>
/// Keeps the code in force and a new one waiting to be used (their hashes only) in access.json under Demo:StatePath,
/// apart from the lead's data, so a reset never brings an old code back. Until "Forgot the code" first writes it, the code
/// in force is Demo:AccessCode. One instance for the app: it holds the codes in memory and alone writes the file.
/// </summary>
public sealed class DemoAccessService(
    IOptions<DemoOptions> options,
    IOptions<JwtOptions> jwt,
    IDemoAccessMailer mailer,
    IHostEnvironment environment,
    IClock clock,
    ILogger<DemoAccessService> logger) : IDemoAccessService
{
    private sealed record Codes(string? Current, string? Pending);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private Codes? _codes;

    private string FilePath => Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.StatePath, "access.json"));

    public async Task<bool> HasAccessAsync(string? token, CancellationToken cancellationToken = default)
        => DemoAccessRules.ValidToken(token, new DateTimeOffset(clock.UtcNow, TimeSpan.Zero), (await CodesAsync(cancellationToken)).Current, jwt.Value.SigningKey);

    public async Task<(string Token, DateTimeOffset ExpiresAt)> EnterAsync(string code, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var codes = await LoadAsync(cancellationToken);
            if (DemoAccessRules.Matches(code, codes.Pending))
            {
                // the new code's first use: the old one, and every browser that entered it, stop working
                codes = new Codes(codes.Pending, null);
                await SaveAsync(codes, cancellationToken);
                logger.LogWarning("The demo's new access code was used: the old one no longer works.");
            }
            else if (!DemoAccessRules.Matches(code, codes.Current))
            {
                throw new UnauthenticatedException(ErrorCodes.DemoAccessCodeWrong, "That isn't the access code.");
            }

            var expiresAt = new DateTimeOffset(clock.UtcNow, TimeSpan.Zero).AddDays(options.Value.AccessDays);
            return (DemoAccessRules.Token(expiresAt, codes.Current!, jwt.Value.SigningKey), expiresAt);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SendNewCodeAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Value.AccessCodeMail.Configured)
        {
            throw new ServiceUnavailableException(ErrorCodes.DemoAccessMailUnavailable, "A new code can't be sent: the demo has no mail account for it.");
        }

        var code = DemoAccessRules.NewCode();
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var codes = await LoadAsync(cancellationToken);
            await mailer.SendAsync(code, cancellationToken);
            // only once it is on its way: a code nobody received must never replace one
            await SaveAsync(codes with { Pending = DemoAccessRules.Hash(code) }, cancellationToken);
            logger.LogWarning("A new demo access code was emailed to the owner.");
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<Codes> CodesAsync(CancellationToken cancellationToken)
    {
        if (_codes is { } codes)
        {
            return codes;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            return await LoadAsync(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    // called holding the lock
    private async Task<Codes> LoadAsync(CancellationToken cancellationToken)
    {
        if (_codes is not null)
        {
            return _codes;
        }

        _codes = File.Exists(FilePath)
            ? JsonSerializer.Deserialize<Codes>(await File.ReadAllTextAsync(FilePath, cancellationToken))!
            : new Codes(options.Value.AccessCode.Length > 0 ? DemoAccessRules.Hash(options.Value.AccessCode) : null, null);
        return _codes;
    }

    private async Task SaveAsync(Codes codes, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(codes), cancellationToken);
        File.Move(temporary, FilePath, overwrite: true);
        _codes = codes;
    }
}
