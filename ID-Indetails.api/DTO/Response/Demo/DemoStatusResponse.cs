namespace ID_Indetails.api.DTO.Response.Demo;

/// <param name="Access">Whether this browser has entered the access code (its cookie is valid).</param>
public sealed record DemoStatusResponse(bool Enabled, bool Access);

/// <param name="State"><c>idle</c>, <c>queued</c>, <c>running</c>, <c>done</c> or <c>failed</c>.</param>
/// <param name="At">When the state was reached (UTC); null when idle or queued.</param>
public sealed record DemoResetResponse(string State, DateTime? At);
