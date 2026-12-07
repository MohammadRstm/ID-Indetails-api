using Shouldly;

namespace LeadSearchPilot.Tests;

public class ClientMatcherTests
{
    private static readonly ClientMatcher Matcher = new(
    [
        new ClientEntry("Cedar Heights Development", "Cedar Heights Development S.A.L.", "cedarheights.example", ["+961 3 123 456"]),
        new ClientEntry("شركة الأرز للتطوير", "", "", []),
        new ClientEntry("Nova", "", "", ["00971 50 987 6543"]),
    ]);

    [Theory]
    [InlineData("Cedar Heights Development SAL", "cedar heights development")]
    [InlineData("CEDAR-HEIGHTS Development, s.a.l.", "cedar heights development")]
    [InlineData("Café Étoile SARL", "cafe etoile")]
    [InlineData("شركة الأرز للتطوير ش.م.ل", "الارز للتطوير")]
    [InlineData("مؤسسة إعمار", "موسسه اعمار")]
    [InlineData("", "")]
    public void NormalizeName_unifies_case_accents_arabic_forms_and_legal_suffixes(string input, string expected)
    {
        ClientMatcher.NormalizeName(input).ShouldBe(expected);
    }

    [Fact]
    public void Same_name_after_normalising_is_a_client()
    {
        Matcher.Match("CEDAR HEIGHTS DEVELOPMENT s.a.l", "https://news.example/story", "").ShouldBe(ClientMatcher.Client);
    }

    [Fact]
    public void Arabic_name_with_other_letter_forms_and_a_legal_suffix_is_a_client()
    {
        Matcher.Match("شركة الارز للتطوير ش.م.ل.", "https://news.example/a", "").ShouldBe(ClientMatcher.Client);
    }

    [Fact]
    public void The_clients_own_site_or_a_subdomain_of_it_is_a_client()
    {
        Matcher.Match("Unknown", "https://www.cedarheights.example/projects/new", "").ShouldBe(ClientMatcher.Client);
        Matcher.Match("Unknown", "https://careers.cedarheights.example/", "").ShouldBe(ClientMatcher.Client);
    }

    [Fact]
    public void A_contact_email_on_the_clients_domain_is_a_client()
    {
        Matcher.Match("Unknown", "https://tenders.example/1", "info@cedarheights.example").ShouldBe(ClientMatcher.Client);
    }

    [Fact]
    public void A_phone_that_ends_with_the_same_eight_digits_is_a_client()
    {
        Matcher.Match("Unknown", "https://x.example", "+961-3-123456").ShouldBe(ClientMatcher.Client);
        Matcher.Match("Unknown", "https://x.example", "+971509876543").ShouldBe(ClientMatcher.Client);
    }

    [Fact]
    public void A_name_that_contains_a_clients_name_is_a_possible_client()
    {
        Matcher.Match("Cedar Heights Development Hospitality", "https://x.example", "").ShouldBe(ClientMatcher.Possible);
    }

    [Fact]
    public void A_short_single_word_never_makes_a_possible_match()
    {
        Matcher.Match("Nova Hotels Group", "https://x.example", "").ShouldBe(ClientMatcher.NotClient);
    }

    [Fact]
    public void Unrelated_names_sites_and_phones_are_not_clients()
    {
        Matcher.Match("Blue Coast Hotels", "https://bluecoast.example", "+233 20 111 2222").ShouldBe(ClientMatcher.NotClient);
        Matcher.Match("", "https://notcedarheights.example", "").ShouldBe(ClientMatcher.NotClient);
    }

    [Fact]
    public void Load_reads_the_csv_columns_and_splits_phones()
    {
        var path = Path.Combine(Path.GetTempPath(), $"clients-{Guid.NewGuid():N}.csv");
        try
        {
            File.WriteAllText(path, "name,organisation,domain,phones\n\"Nour, Villas\",,nourvillas.example,+961 1 234 567; +961 70 000 111\n");
            var matcher = ClientMatcher.Load(path);
            matcher.Match("", "https://shop.nourvillas.example", "").ShouldBe(ClientMatcher.Client);
            matcher.Match("", "https://x.example", "70000111").ShouldBe(ClientMatcher.Client);
            matcher.Match("Nour Villas", "https://x.example", "").ShouldBe(ClientMatcher.Client);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
