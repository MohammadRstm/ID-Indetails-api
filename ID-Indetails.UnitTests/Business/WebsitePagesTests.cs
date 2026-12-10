using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ID_Indetails.api.Business.Website;
using ID_Indetails.api.DTO.Response.Website;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class WebsitePagesTests
{
    private const string Origin = "https://id-indetails.com";

    [Theory]
    [InlineData("/", WebsitePageKind.Home, null)]
    [InlineData("/projects", WebsitePageKind.Home, null)]
    [InlineData("/projects/", WebsitePageKind.Home, null)]
    [InlineData("/projects/villa-rizk", WebsitePageKind.Project, "villa-rizk")]
    [InlineData("/projects/villa-rizk/", WebsitePageKind.Project, "villa-rizk")]
    [InlineData("/projects/villa-rizk/photos", WebsitePageKind.NotFound, null)]
    [InlineData("/studio", WebsitePageKind.Studio, null)]
    [InlineData("/contact/", WebsitePageKind.Contact, null)]
    [InlineData("/privacy", WebsitePageKind.Privacy, null)]
    [InlineData("/about", WebsitePageKind.NotFound, null)]
    [InlineData("studio", WebsitePageKind.NotFound, null)]
    [InlineData("", WebsitePageKind.NotFound, null)]
    [InlineData(null, WebsitePageKind.NotFound, null)]
    public void Addresses_are_read_the_way_the_website_reads_them(string? path, WebsitePageKind kind, string? slug)
        => WebsiteRoute.Of(path).ShouldBe(new WebsiteRoute(kind, slug));

    [Fact]
    public void A_project_page_has_its_title_as_heading_and_says_what_and_where_it_is()
    {
        var page = WebsitePages.Build("/projects/villa-rizk", Site(Project()), Origin);

        page.Status.ShouldBe(200);
        page.Head.ShouldContain("<title>Villa Rizk · Villa in Beirut, Lebanon · ID-Indetails</title>");
        page.Head.ShouldContain($"<link rel=\"canonical\" href=\"{Origin}/projects/villa-rizk\">");
        page.Head.ShouldContain($"<meta property=\"og:image\" content=\"{Origin}/api/public/website/files/2\">");
        page.Head.ShouldNotContain("noindex");
        page.Body.ShouldContain("<h1>Villa Rizk</h1>");
        page.Body.ShouldContain("<p>A family villa with <strong>38 rooms</strong>.</p><p>Built in stone.</p>");
        page.Body.ShouldContain("alt=\"The villa at dusk\"");
    }

    [Fact]
    public void A_project_is_described_to_search_engines_with_its_photos_and_place()
    {
        var graph = Graph(WebsitePages.Build("/projects/villa-rizk", Site(Project()), Origin).Head);

        var work = Thing(graph, "CreativeWork");
        work.GetProperty("name").GetString().ShouldBe("Villa Rizk");
        work.GetProperty("description").GetString().ShouldBe("A family villa with 38 rooms. Built in stone.");
        work.GetProperty("creator").GetProperty("@id").GetString().ShouldBe($"{Origin}/#organization");
        work.GetProperty("locationCreated").GetProperty("address").GetProperty("addressCountry").GetString().ShouldBe("LB");
        work.GetProperty("image").EnumerateArray().Select(i => i.GetProperty("contentUrl").GetString())
            .ShouldBe([$"{Origin}/api/public/website/files/2", $"{Origin}/api/public/website/files/3"]);
        Thing(graph, "BreadcrumbList").GetProperty("itemListElement").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public void An_approximate_position_is_not_given_as_the_project_s_own()
    {
        var project = Project() with { Location = new PublicPlace("Beirut", "Lebanon", "LB", 33.89m, 35.5m, Approximate: true) };

        var work = Thing(Graph(WebsitePages.Build("/projects/villa-rizk", Site(project), Origin).Head), "CreativeWork");

        work.GetProperty("locationCreated").TryGetProperty("geo", out _).ShouldBeFalse();
    }

    [Fact]
    public void The_company_is_described_with_its_logo_studios_and_profiles()
    {
        var organization = Thing(Graph(WebsitePages.Build("/", Site(Project()), Origin).Head), "Organization");

        organization.GetProperty("@id").GetString().ShouldBe($"{Origin}/#organization");
        organization.GetProperty("logo").GetString().ShouldBe($"{Origin}/favicon.svg");
        organization.GetProperty("email").GetString().ShouldBe("contact@example.com");
        organization.GetProperty("sameAs").EnumerateArray().Select(s => s.GetString()).ShouldBe(["https://www.instagram.com/example"]);
        var studio = organization.GetProperty("department").EnumerateArray().Single();
        studio.GetProperty("@type").GetString().ShouldBe("LocalBusiness");
        studio.GetProperty("telephone").GetString().ShouldBe("+961 1 234 567");
        studio.GetProperty("address").GetProperty("addressLocality").GetString().ShouldBe("Beirut");
    }

    [Fact]
    public void The_home_page_lists_every_project_with_a_link()
    {
        var page = WebsitePages.Build("/", Site(Project(), Project("Le Gray", "le-gray")), Origin);

        page.Status.ShouldBe(200);
        page.Head.ShouldContain($"<link rel=\"canonical\" href=\"{Origin}/\">");
        page.Body.ShouldContain("<a href=\"/projects/villa-rizk\">Villa Rizk</a>");
        page.Body.ShouldContain("<a href=\"/projects/le-gray\">Le Gray</a>");
    }

    [Fact]
    public void The_projects_address_is_the_home_page()
        => WebsitePages.Build("/projects", Site(Project()), Origin).Head.ShouldContain($"<link rel=\"canonical\" href=\"{Origin}/\">");

    [Theory]
    [InlineData("/projects/gone", "Project not found")]
    [InlineData("/nowhere", "Page not found")]
    public void An_address_that_is_no_page_is_a_404_that_asks_not_to_be_indexed(string path, string heading)
    {
        var page = WebsitePages.Build(path, Site(Project()), Origin);

        page.Status.ShouldBe(404);
        page.Head.ShouldContain("<meta name=\"robots\" content=\"noindex\">");
        page.Head.ShouldNotContain("canonical");
        page.Body.ShouldContain($"<h1>{heading}</h1>");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/projects/villa-rizk")]
    [InlineData("/studio")]
    public void Under_construction_the_pages_are_a_503_that_asks_not_to_be_indexed(string path)
    {
        var page = WebsitePages.Build(path, Site(Project()) with { UnderConstruction = true }, Origin);

        page.Status.ShouldBe(503);
        page.Head.ShouldContain("noindex");
        page.Body.ShouldContain("<h1>Under construction</h1>");
        page.Body.ShouldNotContain("/studio");
    }

    [Theory]
    [InlineData("/contact")]
    [InlineData("/privacy")]
    public void Under_construction_contact_and_privacy_stay_open(string path)
    {
        var page = WebsitePages.Build(path, Site(Project()) with { UnderConstruction = true }, Origin);

        page.Status.ShouldBe(200);
        page.Body.ShouldNotContain("/studio");
    }

    [Fact]
    public void The_contact_page_gives_the_email_phones_and_addresses()
    {
        var page = WebsitePages.Build("/contact", Site(Project()), Origin);

        page.Body.ShouldContain("<a href=\"mailto:contact@example.com\">contact@example.com</a>");
        page.Body.ShouldContain("<a href=\"tel:+9611234567\">+961 1 234 567</a>");
        page.Body.ShouldContain("<p>Mar Mikhael, Beirut</p>");
        Graph(page.Head).ShouldContain(t => t.GetProperty("@type").GetString() == "ContactPage");
    }

    [Fact]
    public void The_studio_page_describes_each_service()
    {
        var page = WebsitePages.Build("/studio", Site(Project()), Origin);

        page.Body.ShouldContain("<h3>Interior design</h3>");
        var service = Thing(Graph(page.Head), "Service");
        service.GetProperty("name").GetString().ShouldBe("Interior design");
        service.GetProperty("areaServed").EnumerateArray().Select(a => a.GetProperty("name").GetString()).ShouldBe(["Lebanon"]);
    }

    [Fact]
    public void Text_typed_in_the_website_area_can_t_add_markup_or_end_the_structured_data()
    {
        var project = Project("Villa <script>alert(1)</script>", "villa") with
        {
            Description = "Ends here </script><script>alert(2)</script> & \"quoted\"",
            Hero = new PublicImage("/api/public/website/files/2", "\"><img src=x onerror=alert(3)>"),
        };

        var page = WebsitePages.Build("/projects/villa", Site(project), Origin);

        page.Body.ShouldNotContain("<script");
        page.Body.ShouldNotContain("<img src=x");
        page.Head.ShouldNotContain("<img src=x");
        Regex.Matches(page.Head, "<script").Count.ShouldBe(1);
        Regex.Matches(page.Head, "</script>").Count.ShouldBe(1);
        Thing(Graph(page.Head), "CreativeWork").GetProperty("name").GetString().ShouldBe("Villa <script>alert(1)</script>");
    }

    [Fact]
    public void Descriptions_are_cut_after_a_word_and_lose_their_stars()
    {
        WebsiteText.Summary("A **bold** start.").ShouldBe("A bold start.");
        var summary = WebsiteText.Summary(string.Join(' ', Enumerable.Repeat("stone", 60)));
        summary.Length.ShouldBeLessThanOrEqualTo(160);
        summary.ShouldEndWith("stone…");
    }

    [Fact]
    public void Paragraphs_keep_their_line_breaks_and_stress()
        => WebsiteText.Paragraphs("One\nline **two**\r\n\r\nThree <b>").ShouldBe("<p>One<br>line <strong>two</strong></p><p>Three &lt;b&gt;</p>");

    [Fact]
    public void The_sitemap_lists_the_pages_and_each_project_with_its_photos()
    {
        var changed = new Dictionary<string, DateTime> { ["villa-rizk"] = new(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc) };

        var sitemap = XDocument.Parse(WebsiteSitemap.Build(Site(Project()), changed, Origin));

        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        XNamespace image = "http://www.google.com/schemas/sitemap-image/1.1";
        sitemap.Descendants(ns + "loc").Select(l => l.Value)
            .ShouldBe([$"{Origin}/", $"{Origin}/studio", $"{Origin}/contact", $"{Origin}/projects/villa-rizk"]);
        var project = sitemap.Descendants(ns + "url").Last();
        project.Element(ns + "lastmod")!.Value.ShouldBe("2026-11-02T09:30:00Z");
        project.Descendants(image + "loc").Select(l => l.Value)
            .ShouldBe([$"{Origin}/api/public/website/files/2", $"{Origin}/api/public/website/files/3"]);
    }

    [Fact]
    public void Under_construction_the_sitemap_lists_only_contact()
    {
        var sitemap = XDocument.Parse(WebsiteSitemap.Build(Site(Project()) with { UnderConstruction = true }, new Dictionary<string, DateTime>(), Origin));

        sitemap.Descendants().Where(e => e.Name.LocalName == "loc").Select(l => l.Value).ShouldBe([$"{Origin}/contact"]);
    }

    [Fact]
    public void The_llms_text_names_the_company_its_studios_and_projects()
    {
        var text = WebsiteLlmsText.Build(Site(Project()), Origin);

        text.ShouldStartWith("# ID-Indetails\n\n> ID-Indetails is an architecture studio offering Interior design, with studios in Beirut, Lebanon.");
        text.ShouldContain("- Studio in Beirut, Lebanon: Mar Mikhael, Beirut, +961 1 234 567");
        text.ShouldContain($"- [Villa Rizk]({Origin}/projects/villa-rizk): Villa in Beirut, Lebanon, 2024, completed.");
    }

    [Fact]
    public void Under_construction_the_llms_text_leaves_the_projects_out()
        => WebsiteLlmsText.Build(Site(Project()) with { UnderConstruction = true }, Origin).ShouldNotContain("/projects/");

    private static PublicWebsiteProject Project(string title = "Villa Rizk", string slug = "villa-rizk") => new(
        1,
        slug,
        title,
        "villa",
        "Villa",
        "completed",
        "The Rizk family",
        new PublicPlace("Beirut", "Lebanon", "LB", 33.8938m, 35.5018m, Approximate: false),
        2024,
        "A family villa with **38 rooms**.\n\nBuilt in stone.",
        "/api/public/website/files/1",
        new PublicImage("/api/public/website/files/2", "The villa at dusk"),
        [new PublicImage("/api/public/website/files/3", "The terrace")],
        null,
        [],
        ShowInConveyor: true,
        ConveyorOrder: 1);

    private static PublicSite Site(params PublicWebsiteProject[] projects) => new(
        projects,
        [new PublicWebsiteOffering(1, "Interior design", "Rooms shaped by light.")],
        [new PublicWebsiteLocation(1, "Beirut", "Lebanon", "LB", 33.9m, 35.5m, "Mar Mikhael, Beirut", "+961 1 234 567")],
        "contact@example.com",
        [new PublicWebsiteSocialLink(1, "Instagram", "https://www.instagram.com/example")],
        null,
        UnderConstruction: false);

    private static List<JsonElement> Graph(string head)
    {
        var json = Regex.Match(head, "<script type=\"application/ld\\+json\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("@context").GetString().ShouldBe("https://schema.org");
        return document.RootElement.GetProperty("@graph").EnumerateArray().Select(t => t.Clone()).ToList();
    }

    private static JsonElement Thing(IEnumerable<JsonElement> graph, string type) => graph.Single(t => t.GetProperty("@type").GetString() == type);
}
