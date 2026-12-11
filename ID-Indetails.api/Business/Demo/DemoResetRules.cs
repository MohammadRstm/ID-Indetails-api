using System.Text.Json;
using ID_Indetails.api.DTO.Response.Demo;

namespace ID_Indetails.api.Business.Demo;

/// <summary>
/// How the API and the reset container (deploy/demo-reset.sh) talk, through files in Demo:StatePath: the API leaves
/// reset.request; the container takes it and writes reset.status as it goes ({"state":"running|done|failed","at":"…"}).
/// </summary>
public static class DemoResetRules
{
    public const string RequestFile = "reset.request";
    public const string StatusFile = "reset.status";

    public const string Idle = "idle";
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record Written(string? State, DateTime? At);

    public static DemoResetResponse Read(Written? written)
        => written?.State is Running or Done or Failed
            ? new DemoResetResponse(written.State, written.At?.ToUniversalTime())
            : new DemoResetResponse(Idle, null);
}
