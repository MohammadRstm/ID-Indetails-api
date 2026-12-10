namespace ID_Indetails.api.Enums;

/// <summary>
/// Where a job opening stands. Only an open one is on the website's careers page and takes applications; a closed one
/// can open again. A job whose closing day has passed is closed (see <c>TalentRules.IsOpen</c>).
/// </summary>
public enum JobPositionStatus
{
    Draft,
    Open,
    Closed,
}
