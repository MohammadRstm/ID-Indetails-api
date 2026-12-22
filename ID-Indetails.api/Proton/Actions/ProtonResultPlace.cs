using ID_Indetails.api.Constants;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Proton.Ui;

namespace ID_Indetails.api.Proton.Actions;

/// <summary>
/// Where the result of a change shows in the app (16 December 2026). Once the change is done (on its card's Confirm, a
/// yes in the user's own words, or at once) the app opens it, so the person sees the result there: a new client in the
/// clients list, a new post on Social media's posts page, a payment on its project's payments tab. It is said in the
/// words of <c>open_record</c>, <c>open_page</c> and <c>open_surface</c>, and opened through them, so it opens only a
/// place this user could open by asking for it. <see cref="Nowhere"/> says why a change has no place to show.
/// </summary>
public abstract record ProtonResultPlace
{
    private ProtonResultPlace()
    {
    }

    /// <summary>A record's own page: a project (on a tab, and a part of it), a client, a person, a website project.</summary>
    public sealed record Record(OpenRecordInput Open) : ProtonResultPlace;

    /// <summary>A page: on a tab, in a business, filtered to a client's projects, or on one lead or job.</summary>
    public sealed record Page(OpenPageInput Open) : ProtonResultPlace;

    /// <summary>A window on its own page: an invoice, a BOQ in its editor, a chat, a settings section.</summary>
    public sealed record Surface(OpenSurfaceInput Open) : ProtonResultPlace;

    /// <summary>The result shows nowhere the app can open, and why, in words.</summary>
    public sealed record Nowhere(string Why) : ProtonResultPlace;

    /// <summary>
    /// The first of these places that opens for this user, for a result that shows in a different place depending on
    /// who they are: an employee's own page, else the list an admin keeps.
    /// </summary>
    public sealed record FirstOf(IReadOnlyList<ProtonResultPlace> Places) : ProtonResultPlace
    {
        public bool Equals(FirstOf? other) => other is not null && Places.SequenceEqual(other.Places);

        public override int GetHashCode() => Places.Aggregate(0, (hash, place) => HashCode.Combine(hash, place));
    }

    /// <inheritdoc cref="FirstOf"/>
    public static ProtonResultPlace Either(params ProtonResultPlace[] places) => new FirstOf(places);

    /// <summary>A record's page, optionally on one of a project's tabs and a part of it.</summary>
    public static ProtonResultPlace Of(ProtonRef record, ProtonProjectSection? section = null, ProtonProjectPart? part = null)
        => Of(record.Type, record.Id, section, part);

    /// <inheritdoc cref="Of(ProtonRef, ProtonProjectSection?, ProtonProjectPart?)"/>
    public static ProtonResultPlace Of(ProtonRefType type, long id, ProtonProjectSection? section = null, ProtonProjectPart? part = null)
        => new Record(new OpenRecordInput { Type = type, Id = id, Section = section, Part = part });

    /// <summary>A page, in the business <paramref name="domain"/> (a code: design or execution) or the user's own when null.</summary>
    public static ProtonResultPlace OnPage(ProtonPage page, string? domain = null, ProtonPageTab? tab = null)
        => new Page(new OpenPageInput { Page = page, Domain = DomainOf(domain), Tab = tab });

    /// <summary>A window, for the record <paramref name="id"/> when it needs one, on its item <paramref name="itemId"/>.</summary>
    public static ProtonResultPlace OnSurface(ProtonSurface surface, long? id = null, long? itemId = null, string? domain = null)
        => new Surface(new OpenSurfaceInput { Surface = surface, Id = id, ItemId = itemId, Domain = DomainOf(domain) });

    /// <summary>A section of Settings, in the business <paramref name="domain"/> (a code), or the user's own when null.</summary>
    public static ProtonResultPlace InSettings(ProtonSettingsSection section, string? domain = null)
        => new Surface(new OpenSurfaceInput { Surface = ProtonSurface.SettingsSection, Section = section, Domain = DomainOf(domain) });

    /// <summary>A tab of the company overview.</summary>
    public static ProtonResultPlace OnCompanyTab(ProtonCompanyTab tab)
        => new Surface(new OpenSurfaceInput { Surface = ProtonSurface.CompanyOverviewTab, Tab = tab });

    /// <summary>A business's code as open_page and open_surface take it; null for any other (the user's own business then).</summary>
    public static ProtonDomain? DomainOf(string? code) => code switch
    {
        DomainCodes.Design => ProtonDomain.Design,
        DomainCodes.Execution => ProtonDomain.Execution,
        _ => null,
    };

    /// <summary>The tool that opens it and that tool's input; null for <see cref="Nowhere"/>.</summary>
    internal (string Tool, object Input)? Opener => this switch
    {
        Record record => (OpenRecordTool.ToolName, record.Open),
        Page page => (OpenPageTool.ToolName, page.Open),
        Surface surface => (OpenSurfaceTool.ToolName, surface.Open),
        _ => null,
    };
}
