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

    private static void Visit(JsonObject node, string what, ref int choices)
    {
        foreach (var keyword in (string[])["oneOf", "allOf", "not", "if"])
        {
            if (node.ContainsKey(keyword))
            {
                throw new NotSupportedException($"The on-device model does not support '{keyword}' in {what}.");
            }
        }

        node.Remove("pattern");
        node.Remove("$schema");

        if (node["type"] is JsonArray types)
        {
            var named = types.Select(t => t?.GetValue<string>()).Where(t => t != "null").ToList();
            if (named.Count != 1)
            {
                throw new NotSupportedException($"The on-device model needs one type for each value in {what}.");
            }

            node["type"] = named[0];
        }

        if (node["anyOf"] is JsonArray anyOf)
        {
            foreach (var option in anyOf.OfType<JsonObject>().Where(IsNull).ToList())
            {
                anyOf.Remove(option);
            }

            if (anyOf is [JsonObject only])
            {
                // A nullable value: the model gives the value, which the schema allows either way.
                node.Remove("anyOf");
                foreach (var (key, value) in only.ToList())
                {
                    only.Remove(key);
                    node.TryAdd(key, value);
                }

                // The merged schema is checked as a whole, as if it had been written that way.
                Visit(node, what, ref choices);
                return;
            }
            else
            {
                if (!node.ContainsKey("title"))
                {
                    node["title"] = "Choice" + (++choices).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }

        if (node["enum"] is JsonArray values && !node.ContainsKey("type"))
        {
            if (!values.All(v => v?.GetValueKind() == JsonValueKind.String))
            {
                throw new NotSupportedException($"The on-device model supports only string enums in {what}.");
            }

            node["type"] = "string";
        }

        if (!node.ContainsKey("type") && !node.ContainsKey("$ref") && !node.ContainsKey("anyOf") && !node.ContainsKey("const"))
        {
            throw new NotSupportedException($"The on-device model needs a type for each value in {what}.");
        }

        if (node["properties"] is JsonObject properties)
        {
            if (!node.ContainsKey("x-order"))
            {
                node["x-order"] = new JsonArray([.. properties.Select(p => (JsonNode)JsonValue.Create(p.Key))]);
            }

            // WARNING: an optional property can keep the model generating without end (see the remarks), so every
            // property is required, as a nullable one already becomes its non-null type. One that refers to a schema
            // keeps what the input said: a nullable reference back to its own type could otherwise never end.
            var required = node["required"] is JsonArray listed
                ? listed.Select(n => n?.GetValue<string>()).ToHashSet(StringComparer.Ordinal)
                : [];
            node["required"] = new JsonArray([.. properties
                .Where(p => !Refers(p.Value) || required.Contains(p.Key))
                .Select(p => (JsonNode)JsonValue.Create(p.Key))]);

            foreach (var (_, value) in properties)
            {
                VisitChild(value, what, ref choices);
            }
        }

        if (node["$defs"] is JsonObject definitions)
        {
            foreach (var (name, value) in definitions)
            {
                if (value is JsonObject definition && !definition.ContainsKey("title"))
                {
                    definition["title"] = name;
                }

                VisitChild(value, what, ref choices);
            }
        }

        VisitChild(node["items"], what, ref choices);
        VisitChild(node["additionalProperties"], what, ref choices);
        if (node["anyOf"] is JsonArray remaining)
        {
            foreach (var option in remaining)
            {
                VisitChild(option, what, ref choices);
            }
        }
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
        option.Count == 1 && option["type"] is JsonValue type && type.GetValueKind() == JsonValueKind.String && type.GetValue<string>() == "null";
}
