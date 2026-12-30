using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Proton.Ui;
using ID_Indetails.api.Services.Connector;
using Microsoft.Extensions.Options;

namespace ID_Indetails.UnitTests.Connector;

public sealed class ConnectorLinksTests
{
    private static readonly ConnectorLinks Links = new(Options.Create(new FrontendOptions { BaseUrl = "https://app.example.com/" }));

    [Fact]
    public void A_link_holds_page_names_and_ids_and_never_a_name_or_a_value()
    {
        var project = new ProtonRef(ProtonRefType.Project, 42, "Villa Mounir, USD 90,000", "design");

        var link = Links.To(project);

        Assert.StartsWith("https://app.example.com/open?", link);
        Assert.Contains("type=open_project", link);
        Assert.Contains("id=42", link);
        Assert.DoesNotContain("Villa", link);
        Assert.DoesNotContain("90", link);
    }

    [Fact]
    public void Where_to_scroll_on_the_page_stays_out_too()
    {
        var project = new ProtonRef(ProtonRefType.Project, 42, "Villa", "design");
        var command = ProtonUiCommand.Open(project) with
        {
            Spot = Enum.GetValues<ProtonSpot>()[0],
            Row = new ProtonRow(ProtonRefType.Payment, 7, ProtonUiCommand.Open(project)),
        };

        Assert.Equal(Links.To(project), Links.To(command));
    }

    [Fact]
    public void A_waiting_change_has_its_own_page()
    {
        var id = Guid.NewGuid();

        Assert.Equal($"https://app.example.com/connect/change/{id}", Links.ToChange(id));
    }
}
