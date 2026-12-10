using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>Which search, objective and approach found a lead, so each objective's yield can be measured.</summary>
public class LeadHit
{
    public long Id { get; set; }

    public long LeadId { get; set; }

    public long RunId { get; set; }

    public long ObjectiveId { get; set; }

    public LeadApproach Approach { get; set; }

    public Lead Lead { get; set; } = null!;
}
