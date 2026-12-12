namespace ID_Indetails.api.Enums;

/// <summary>What a Lead Search run does. Stored as snake_case.</summary>
public enum LeadSearchRunKind
{
    /// <summary>Every active objective, then triage, the check and scoring.</summary>
    Search,

    /// <summary>Claude searches around one lead and adds what it finds.</summary>
    DeeperLook,

    /// <summary>Claude drafts objectives from the profile; they are added switched off, for a person to review.</summary>
    ObjectiveDraft,
}
