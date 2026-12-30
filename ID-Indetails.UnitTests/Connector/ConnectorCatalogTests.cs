using ID_Indetails.api.Connector;
using ID_Indetails.api.Proton.Actions;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.UnitTests.Proton;

namespace ID_Indetails.UnitTests.Connector;

/// <summary>What Claude and ChatGPT are offered of Proton's tools, and how each reads there.</summary>
public sealed class ConnectorCatalogTests
{
    /// <summary>The longest description ChatGPT takes.</summary>
    private const int MaxDescription = 1_024;

    private static readonly IReadOnlyList<IProtonTool> Offered = [.. ProtonTestTools.All.Where(ConnectorCatalog.IsOffered)];

    [Fact]
    public void Every_changing_tool_runs_at_once_or_waits_exactly_as_Protons_own_rule_says()
    {
        foreach (var tool in Offered.OfType<IProtonActionTool>())
        {
            var expected = tool.RunsAtOnce || ProtonCoverage.MayRunWithoutCard(tool.Name) ? ConnectorToolKind.Everyday : ConnectorToolKind.Sensitive;
            Assert.True(ConnectorCatalog.KindOf(tool) == expected, tool.Name);
        }

        Assert.All(Offered.Where(t => t is not IProtonActionTool), t => Assert.Equal(ConnectorToolKind.Reading, ConnectorCatalog.KindOf(t)));
    }

    [Fact]
    public void The_apps_are_told_honestly_what_changes_something_and_only_a_sensitive_change_draws_the_card()
    {
        foreach (var tool in Offered)
        {
            var described = ConnectorCatalog.Describe(tool);
            var kind = ConnectorCatalog.KindOf(tool);

            Assert.Equal(kind == ConnectorToolKind.Reading, described.Annotations!.ReadOnlyHint);
            Assert.NotNull(described.Annotations.DestructiveHint);
            Assert.NotNull(described.Annotations.OpenWorldHint);
            Assert.Equal(kind == ConnectorToolKind.Sensitive, described.Meta is not null);
        }
    }

    [Fact]
    public void No_text_sends_the_AI_to_something_only_Protons_panel_has()
    {
        var problems = new List<string>();
        foreach (var tool in Offered)
        {
            var text = ConnectorCatalog.DescriptionOf(tool) + ConnectorCatalog.SchemaOf(tool).ToJsonString();
            problems.AddRange(ConnectorCatalog.LeftOut.Where(text.Contains).Select(name => $"{tool.Name} names {name}"));
            if (ConnectorCatalog.KindOf(tool) == ConnectorToolKind.Everyday && (text.Contains("confirm the card", StringComparison.Ordinal) || text.Contains("confirms the card", StringComparison.Ordinal)))
            {
                problems.Add($"{tool.Name} speaks of a card");
            }

            if (ConnectorCatalog.DescriptionOf(tool) is { Length: > MaxDescription } description)
            {
                problems.Add($"{tool.Name} is {description.Length} characters");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Only_an_everyday_change_can_be_asked_to_wait_and_none_takes_what_only_Proton_does()
    {
        foreach (var tool in Offered)
        {
            var inputs = ConnectorCatalog.SchemaOf(tool)["properties"]!.AsObject().Select(p => p.Key).ToHashSet();

            Assert.Equal(ConnectorCatalog.CanAskFirst(tool), inputs.Contains(ConnectorCatalog.AskFirst));
            if (tool is IProtonActionTool)
            {
                Assert.Empty(inputs.Intersect(["open_after", "stay_words", "do_now", "run_at"]));
            }
        }
    }

    [Fact]
    public void Every_name_on_the_two_lists_is_a_tool()
    {
        var names = ProtonTestTools.All.Select(t => t.Name).ToHashSet();

        Assert.Empty(ConnectorCatalog.LeftOut.Except(names));
        Assert.Empty(ConnectorCatalog.MostUsed.Except(names));
        Assert.Empty(ConnectorCatalog.MostUsed.Intersect(ConnectorCatalog.LeftOut));
    }

    [Fact]
    public void Only_the_card_may_confirm_and_nothing_else_of_the_connectors_own_changes_anything_for_good()
    {
        var own = ConnectorOwnTools.Always.Concat(ConnectorOwnTools.WithShortList).ToDictionary(t => t.Name);

        foreach (var name in new[] { ConnectorOwnTools.ConfirmChange, ConnectorOwnTools.ChangeStatus })
        {
            Assert.Equal(["app"], own[name].Meta!["ui"]!["visibility"]!.AsArray().Select(v => v!.GetValue<string>()));
        }

        Assert.Equal([ConnectorOwnTools.ConfirmChange], own.Values.Where(t => t.Annotations!.DestructiveHint == true).Select(t => t.Name));
        Assert.Empty(own.Keys.Intersect(ProtonTestTools.All.Select(t => t.Name)));
    }
}
