namespace ID_Indetails.api.Enums;

/// <summary>
/// Where an application stands in hiring. Only a person moves it: nothing is decided automatically. Any status can be
/// set from any other, so a mistake is undone the same way.
/// </summary>
public enum JobApplicationStatus
{
    New,
    Shortlisted,
    Interview,
    Offer,
    Hired,
    NotSelected,
    Withdrew,
}
