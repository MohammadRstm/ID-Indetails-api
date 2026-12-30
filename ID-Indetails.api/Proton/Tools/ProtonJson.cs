using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace ID_Indetails.api.Proton.Tools;

/// <summary>
/// How tool inputs and outputs look to the model: snake_case names and enum values, unknown input fields refused,
/// and each input record's JSON schema (with its [Description]s) generated from the record itself.
/// </summary>
public static partial class ProtonJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static readonly ConcurrentDictionary<Type, JsonObject> Schemas = new();

    public static JsonObject SchemaOf(Type inputType)
        => (JsonObject)Schemas.GetOrAdd(inputType, BuildSchema).DeepClone();

    public static string Serialize(object value) => JsonSerializer.Serialize(value, value.GetType(), Options);

    /// <summary>What is wrong with an input, by the tool's own names: the framework's message also names our types.</summary>
    public static string Problem(JsonException exception)
    {
        var inputs = string.Join(", ", InputName().Matches(exception.Message).Select(m => m.Value));
        return (inputs.Length > 0, exception.Message.Contains("could not be mapped", StringComparison.Ordinal)) switch
        {
            (true, true) => $"The tool takes no input called {inputs}.",
            (true, false) => $"The tool needs a value for {inputs}.",
            _ => $"The value at {exception.Path ?? "$"} isn't one the tool takes.",
        };
    }

    // a type's name has dots in it, so it never matches
    [GeneratedRegex("'[A-Za-z0-9_]+'")]
    private static partial Regex InputName();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectNullableAnnotations = true,
            NumberHandling = JsonNumberHandling.Strict,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        options.MakeReadOnly();
        return options;
    }

    private static JsonObject BuildSchema(Type inputType)
    {
        var exporter = new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = (context, node) =>
            {
                var description = (context.PropertyInfo?.AttributeProvider ?? context.TypeInfo.Type)
                    .GetCustomAttributes(typeof(DescriptionAttribute), inherit: false)
                    .OfType<DescriptionAttribute>()
                    .FirstOrDefault()?.Description;
                if (description is not null && node is JsonObject schema)
                {
                    schema["description"] = description;
                }

                return node;
            },
        };

        var schema = (JsonObject)Options.GetJsonSchemaAsNode(inputType, exporter);
        // an input with no fields (refresh_page) still needs an object schema the model can fill
        schema["properties"] ??= new JsonObject();
        return schema;
    }
}
