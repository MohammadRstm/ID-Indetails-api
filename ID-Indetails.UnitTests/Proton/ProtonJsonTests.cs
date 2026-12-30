using System.Text.Json;
using ID_Indetails.api.Proton.Tools;
using Shouldly;

namespace ID_Indetails.UnitTests.Proton;

/// <summary>A wrong tool input is answered by the tool's own names, never with the names of our types.</summary>
public class ProtonJsonTests
{
    [Theory]
    [InlineData("""{"id": 2, "kind": "small", "colour": "red"}""", "The tool takes no input called 'colour'.")]
    [InlineData("""{"kind": "small"}""", "The tool needs a value for 'id'.")]
    [InlineData("""{"id": 2, "kind": "huge"}""", "The value at $.kind isn't one the tool takes.")]
    [InlineData("""{"id": "two", "kind": "small"}""", "The value at $.id isn't one the tool takes.")]
    [InlineData("""{"id": 2, "kind": "small", "name": null}""", "The tool needs a value for 'name'.")]
    public void It_says_what_is_wrong_without_naming_our_types(string input, string problem)
    {
        var exception = Should.Throw<JsonException>(() => JsonSerializer.Deserialize<SizeInput>(input, ProtonJson.Options));

        ProtonJson.Problem(exception).ShouldBe(problem);
    }

    private enum Size
    {
        Small,
        Large,
    }

    private sealed record SizeInput
    {
        public required int Id { get; init; }

        public required Size Kind { get; init; }

        public string Name { get; init; } = "";
    }
}
