using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>Where the React client lives, for links placed in emails.</summary>
public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";

    [Required, Url]
    public string BaseUrl { get; init; } = "http://localhost:5173";

    /// <summary>Signup page for invited users; the token is appended as <c>?token=</c>.</summary>
    [Required]
    public string AcceptInvitationPath { get; init; } = "/accept-invitation";

    [Required]
    public string LoginPath { get; init; } = "/login";

    /// <summary>Page that sets a new password from an emailed link; the token is appended as <c>?token=</c>.</summary>
    [Required]
    public string ResetPasswordPath { get; init; } = "/reset-password";

    /// <summary>The client portal's invitation page; the token is appended as <c>?token=</c>.</summary>
    [Required]
    public string PortalInvitationPath { get; init; } = "/portal/invite";

    [Required]
    public string PortalLoginPath { get; init; } = "/portal/login";

    [Required]
    public string PortalResetPasswordPath { get; init; } = "/portal/reset-password";

    /// <summary>Where a person allows Claude or ChatGPT to connect (docs/connector.md).</summary>
    [Required]
    public string ConnectPath { get; init; } = "/connect";

    public string ConnectUrl => $"{BaseUrl.TrimEnd('/')}{ConnectPath}";

    /// <summary>The page showing one change the connector prepared, to confirm it in Hourline instead of in the chat.</summary>
    public string ConnectorChangeUrl(Guid actionId) => $"{BaseUrl.TrimEnd('/')}{ConnectPath}/change/{actionId}";

    /// <summary>The page that opens what a link names, after sign-in; <paramref name="query"/> holds page names and ids only.</summary>
    public string OpenUrl(string query) => $"{BaseUrl.TrimEnd('/')}/open?{query}";

    public string AcceptInvitationUrl(string token)
        => $"{BaseUrl.TrimEnd('/')}{AcceptInvitationPath}?token={Uri.EscapeDataString(token)}";

    public string LoginUrl => $"{BaseUrl.TrimEnd('/')}{LoginPath}";

    public string ResetPasswordUrl(string token)
        => $"{BaseUrl.TrimEnd('/')}{ResetPasswordPath}?token={Uri.EscapeDataString(token)}";

    public string PortalInvitationUrl(string token)
        => $"{BaseUrl.TrimEnd('/')}{PortalInvitationPath}?token={Uri.EscapeDataString(token)}";

    public string PortalLoginUrl => $"{BaseUrl.TrimEnd('/')}{PortalLoginPath}";

    public string PortalResetPasswordUrl(string token)
        => $"{BaseUrl.TrimEnd('/')}{PortalResetPasswordPath}?token={Uri.EscapeDataString(token)}";
}
