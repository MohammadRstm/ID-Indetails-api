namespace ID_Indetails.api.DTO.Request.Demo;

/// <summary>The demo server's access code, as typed on its sign-in page.</summary>
public sealed record DemoAccessRequest
{
    public string Code { get; init; } = string.Empty;
}
