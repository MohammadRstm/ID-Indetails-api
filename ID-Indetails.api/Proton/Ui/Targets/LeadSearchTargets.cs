using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.Proton.Tools;

namespace ID_Indetails.api.Proton.Ui.Targets;

/// <summary>
/// The Leads area (Lead Search): companies and people who may need the company's work, found by search runs. A
/// service, so nothing here carries a business. Opening never starts a search or spends anything.
/// </summary>
public static class LeadSearchTargets
{
    public static readonly ProtonTargetArea Area = new(
        "Leads",
        "Lead Search: who may need the company's work",
        new Dictionary<ProtonPage, ProtonPageSpec>
        {
            [ProtonPage.LeadSearchLeads] = new("the leads", "the leads Lead Search found, not ad leads (lead_id for one)",
                ProtonEndpoint.Of<LeadsController>(nameof(LeadsController.List)), DomainCodes.Leads, Company: true),
            [ProtonPage.LeadSearchSearches] = new("the lead searches", "each search run and what it cost",
                ProtonEndpoint.Of<LeadSearchesController>(nameof(LeadSearchesController.List)), DomainCodes.Leads, Company: true),
            [ProtonPage.LeadSearchSetup] = new("Lead Search's setup", "the company profile and objectives searches use",
                ProtonEndpoint.Of<LeadSearchSetupController>(nameof(LeadSearchSetupController.GetSettings)), DomainCodes.Leads, Company: true),
        },
        new Dictionary<ProtonSurface, ProtonSurfaceSpec>
        {
            [ProtonSurface.StartLeadSearch] = new("the new search window", "set up a new lead search; opening spends nothing",
                ProtonEndpoint.OfWrite<LeadSearchesController>(nameof(LeadSearchesController.Start)), OnlyIn: DomainCodes.Leads),
            [ProtonSurface.LeadDeeperLook] = new("the deeper look window", "a deeper look at one lead; opening spends nothing",
                ProtonEndpoint.OfWrite<LeadsController>(nameof(LeadsController.DeeperLook)), ProtonRefType.LeadSearchLead, DomainCodes.Leads),
            [ProtonSurface.EditLeadProfile] = new("the search profile form", "what the company does and where, for searches",
                ProtonEndpoint.OfWrite<LeadSearchSetupController>(nameof(LeadSearchSetupController.UpdateSettings)), OnlyIn: DomainCodes.Leads),
            [ProtonSurface.NewLeadSearchObjective] = new("the new objective form", "a new kind of lead to look for",
                ProtonEndpoint.OfWrite<LeadSearchSetupController>(nameof(LeadSearchSetupController.CreateObjective)), OnlyIn: DomainCodes.Leads),
        },
        new Dictionary<ProtonRefType, ProtonRecordKind>
        {
            [ProtonRefType.LeadSearchLead] = new("lead", "one lead Lead Search found",
                ProtonEndpoint.Of<LeadsController>(nameof(LeadsController.Get)),
                ProtonEndpoint.Of<LeadsController>(nameof(LeadsController.List)), Area: DomainCodes.Leads),
            [ProtonRefType.LeadSearchRun] = new("lead search", "one search run: what it looked for, found and cost",
                ProtonEndpoint.Of<LeadSearchesController>(nameof(LeadSearchesController.Get)), IdsFrom: "get_lead_searches", Area: DomainCodes.Leads),
            [ProtonRefType.LeadSearchObjective] = new("search objective", "one kind of lead searches look for",
                ProtonEndpoint.Of<LeadSearchSetupController>(nameof(LeadSearchSetupController.ListObjectives)),
                IdsFrom: "get_lead_search_setup", Area: DomainCodes.Leads),
        });
}
