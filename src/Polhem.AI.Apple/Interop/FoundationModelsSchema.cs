using System.Text.Json;
using System.Text.Json.Nodes;

namespace Polhem.AI.Apple.Interop;

/// <summary>
/// Turns a JSON Schema, as <c>Microsoft.Extensions.AI</c> makes it for a function's parameters or a response format,
/// into the form the framework's <c>GenerationSchema</c> decodes.
/// </summary>
/// <remarks>
/// The framework reads a subset of JSON Schema: object, string, integer, number, boolean, array, string enums, const,
/// <c>required</c>, nested objects and <c>$ref</c> into <c>$defs</c>. It refuses a type list, <c>oneOf</c>,
/// <c>allOf</c>, and an <c>anyOf</c> or a definition without a title, and fails at generation time on <c>pattern</c>.
/// So a nullable type becomes its non-null type, <c>anyOf</c> and definitions get titles, <c>pattern</c> is dropped,
/// and properties keep their order through <c>x-order</c> (the framework otherwise sorts them). What cannot be
/// expressed throws <see cref="NotSupportedException"/> rather than being guessed at.
/// <para>
/// Every property of an object is made required, except one that refers to a schema through <c>$ref</c>, which keeps
/// what the input said so that a nullable reference to its own type can end. On macOS 27.2 an array of objects whose properties were all optional
/// kept the model generating without end, past the response's token limit, until the system's model service refused
/// every request for memory pressure; with the properties required the same request finished in seconds.
/// </para>
/// </remarks>
internal static class FoundationModelsSchema
{
    public static string Prepare(JsonElement schema, string what)
    {
        var root = JsonNode.Parse(schema.GetRawText()) as JsonObject
            ?? throw new NotSupportedException($"The on-device model needs {what} to be a JSON Schema object.");
        var choices = 0;
        Visit(root, what, ref choices);
        return root.ToJsonString();
    }

    private const string AnyOf = "anyOf";
    private const string Title = "title";
    private const string Type = "type";

    private static readonly string[] s_unsupported = ["oneOf", "allOf", "not", "if"];

    private static void Visit(JsonObject node, string what, ref int choices)
    {
        if (s_unsupported.FirstOrDefault(node.ContainsKey) is { } keyword)
        {
            throw new NotSupportedException($"The on-device model does not support '{keyword}' in {what}.");
        }

        node.Remove("pattern");
        node.Remove("$schema");
        PrepareType(node, what);

        if (node[AnyOf] is JsonArray anyOf && MergeNullable(node, anyOf, ref choices))
        {
            // The merged schema is checked as a whole, as if it had been written that way.
            Visit(node, what, ref choices);
            return;
        }

        PrepareEnum(node, what);
        if (!node.ContainsKey(Type) && !node.ContainsKey("$ref") && !node.ContainsKey(AnyOf) && !node.ContainsKey("const"))
        {
            throw new NotSupportedException($"The on-device model needs a type for each value in {what}.");
        }

        if (node["properties"] is JsonObject properties)
        {
            PrepareProperties(node, properties);
            foreach (var (_, value) in properties)
            {
                VisitChild(value, what, ref choices);
            }
        }

        if (node["$defs"] is JsonObject definitions)
        {
            foreach (var (name, value) in definitions)
            {
                if (value is JsonObject definition)
                {
                    definition.TryAdd(Title, name);
                }

                VisitChild(value, what, ref choices);
            }
        }

        VisitChild(node["items"], what, ref choices);
        VisitChild(node["additionalProperties"], what, ref choices);
        if (node[AnyOf] is JsonArray remaining)
        {
            foreach (var option in remaining)
            {
                VisitChild(option, what, ref choices);
            }
        }
    }

    private static void PrepareType(JsonObject node, string what)
    {
        if (node[Type] is not JsonArray types)
        {
            return;
        }

        var named = types.Select(t => t?.GetValue<string>()).Where(t => t != "null").ToList();
        if (named.Count != 1)
        {
            throw new NotSupportedException($"The on-device model needs one type for each value in {what}.");
        }

        node[Type] = named[0];
    }

    /// <summary>
    /// Drops the null options of <paramref name="anyOf"/>. When one option is left, it is a nullable value: the option
    /// is merged into <paramref name="node"/> and the method returns <see langword="true"/>, for the node to be checked
    /// again. Otherwise the choice gets a title, which the framework needs.
    /// </summary>
    private static bool MergeNullable(JsonObject node, JsonArray anyOf, ref int choices)
    {
        foreach (var option in anyOf.OfType<JsonObject>().Where(IsNull).ToList())
        {
            anyOf.Remove(option);
        }

        if (anyOf is not [JsonObject only])
        {
            if (!node.ContainsKey(Title))
            {
                node[Title] = "Choice" + (++choices).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return false;
        }

        // A nullable value: the model gives the value, which the schema allows either way.
        node.Remove(AnyOf);
        foreach (var (key, value) in only.ToList())
        {
            only.Remove(key);
            node.TryAdd(key, value);
        }

        return true;
    }

    private static void PrepareEnum(JsonObject node, string what)
    {
        if (node["enum"] is not JsonArray values || node.ContainsKey(Type))
        {
            return;
        }

        if (!values.All(v => v?.GetValueKind() == JsonValueKind.String))
        {
            throw new NotSupportedException($"The on-device model supports only string enums in {what}.");
        }

        node[Type] = "string";
    }

    private static void PrepareProperties(JsonObject node, JsonObject properties)
    {
        node.TryAdd("x-order", new JsonArray([.. properties.Select(p => (JsonNode)JsonValue.Create(p.Key))]));

        // WARNING: an optional property can keep the model generating without end (see the remarks), so every
        // property is required, as a nullable one already becomes its non-null type. One that refers to a schema
        // keeps what the input said: a nullable reference back to its own type could otherwise never end.
        var required = node["required"] is JsonArray listed
            ? listed.Select(n => n?.GetValue<string>()).ToHashSet(StringComparer.Ordinal)
            : [];
        node["required"] = new JsonArray([.. properties
            .Where(p => !Refers(p.Value) || required.Contains(p.Key))
            .Select(p => (JsonNode)JsonValue.Create(p.Key))]);
    }

    private static void VisitChild(JsonNode? child, string what, ref int choices)
    {
        if (child is JsonObject schema)
        {
            Visit(schema, what, ref choices);
        }
    }

    private static bool Refers(JsonNode? schema) => schema switch
    {
        JsonObject o => o.Any(p => p.Key == "$ref" || Refers(p.Value)),
        JsonArray a => a.Any(Refers),
        _ => false,
    };

    private static bool IsNull(JsonObject option) =>
        option.Count == 1 && option[Type] is JsonValue type && type.GetValueKind() == JsonValueKind.String && type.GetValue<string>() == "null";
}
