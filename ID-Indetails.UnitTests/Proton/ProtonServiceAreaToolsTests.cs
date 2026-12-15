using ID_Indetails.api.Controllers;
using ID_Indetails.api.Proton.Tools;
using Shouldly;

namespace ID_Indetails.UnitTests.Proton;

/// <summary>
/// The service areas' tools (the public website, Talent, Lead Search and Social media) stand in for the endpoint whose
/// data they return, so a user is offered them exactly when the page would show it.
/// </summary>
public class ProtonServiceAreaToolsTests
{
    private static IProtonTool Tool(string name) => ProtonTestTools.All.Single(t => t.Name == name);

    [Theory]
    [InlineData("get_website_projects", nameof(WebsiteController.Projects))]
    // it declared the projects' endpoint until 14 December 2026
    [InlineData("get_website_content", nameof(WebsiteController.Content))]
    public void The_website_reads_stand_in_for_their_own_endpoints(string tool, string action)
        => ShouldStandFor(Tool(tool), ProtonEndpoint.Of<WebsiteController>(action));

    private static void ShouldStandFor(IProtonTool tool, ProtonEndpoint endpoint)
    {
        tool.Endpoint.Name.ShouldBe(endpoint.Name, tool.Name);
        tool.Endpoint.Policies.ShouldBe(endpoint.Policies, ignoreOrder: true, tool.Name);
        tool.Endpoint.Writes.ShouldBe(endpoint.Writes, tool.Name);
    }
}
