namespace ID_Indetails.api.Services.Research.Abstraction;

/// <summary>
/// One Exa search. <see cref="PublishedSince"/> drops pages published earlier; <see cref="UserLocation"/> is a
/// two-letter country code; <see cref="HighlightsQuery"/> picks the passages returned beside each page's text.
/// </summary>
public sealed record ExaSearchRequest(
    string Query,
    int NumResults,
    DateOnly? PublishedSince,
    string? UserLocation,
    string? HighlightsQuery,
    int TextMaxCharacters);

/// <summary>
/// One page Exa returned. Its title, text and highlights are Exa's and may not be kept (Exa's terms): they are read by
/// triage and dropped.
/// </summary>
public sealed record ExaResult(string Url, string Title, string? PublishedDate, string Text, string Highlights);

/// <summary>
/// Exa's Search API (exa.ai/docs), as research services use it. Each search holds room under the budget's caps first and
/// is recorded in the ledger at the cost Exa reports. Errors as <see cref="IResearchClaude"/>'s.
/// </summary>
public interface IExaClient
{
    Task<IReadOnlyList<ExaResult>> SearchAsync(
        ResearchBudget budget, string purpose, ExaSearchRequest request, CancellationToken cancellationToken = default);
}
