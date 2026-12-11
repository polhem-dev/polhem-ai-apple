using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Polhem.AI.Apple.Interop;

namespace Polhem.AI.Apple.UnitTests;

/// <summary>Tools and structured responses: what the client sends for them, and what it makes of the model's calls.</summary>
public class ToolsAndSchemaTests
{
    private static readonly AIFunction s_weather = AIFunctionFactory.Create(
        (string city, string? unit) => $"Sunny in {city}", "get_weather", "Gets the weather for a city.");

    private static readonly AIFunction s_time = AIFunctionFactory.Create(() => "noon", "get_time", "Gets the time.");

    private static CancellationToken Ct => CancellationToken.None;

    [Fact(DisplayName = "Functions are offered with their names, descriptions and parameters")]
    public void OffersFunctions()
    {
        var request = AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, "Weather?")], new ChatOptions { Tools = [s_weather] });

        var tool = Assert.Single(request.Tools!);
        Assert.Equal("get_weather", tool.Name);
        Assert.Equal("Gets the weather for a city.", tool.Description);
        var parameters = JsonNode.Parse(tool.Parameters)!;
        Assert.Equal("string", parameters["properties"]!["city"]!["type"]!.GetValue<string>());
        Assert.Equal("string", parameters["properties"]!["unit"]!["type"]!.GetValue<string>());
        Assert.Equal(["city", "unit"], parameters["x-order"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Null(request.ToolChoice);
    }

    [Fact(DisplayName = "With the tool mode None no tools are offered")]
    public void ToolModeNone()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, "Hi")], new ChatOptions { Tools = [s_weather], ToolMode = ChatToolMode.None });

        Assert.Null(request.Tools);
    }

    [Fact(DisplayName = "Requiring a call needs macOS 27 or iOS 27; a required function is offered alone")]
    public void ToolModeRequired()
    {
        var any = new ChatOptions { Tools = [s_weather, s_time], ToolMode = ChatToolMode.RequireAny };
        var one = new ChatOptions { Tools = [s_weather, s_time], ToolMode = ChatToolMode.RequireSpecific("get_time") };
        if (!OperatingSystem.IsMacOSVersionAtLeast(27) && !OperatingSystem.IsIOSVersionAtLeast(27))
        {
            Assert.Throws<NotSupportedException>(() => AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, "Hi")], any));
            return;
        }

        Assert.Equal("required", AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, "Hi")], any).ToolChoice);
        Assert.Equal(2, AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, "Hi")], any).Tools!.Count);
        Assert.Equal("get_time", Assert.Single(AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, "Hi")], one).Tools!).Name);
        Assert.Throws<ArgumentException>(() => AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, "Hi")], new ChatOptions { Tools = [s_weather], ToolMode = ChatToolMode.RequireSpecific("missing") }));
    }

    [Fact(DisplayName = "Calls and their results go into the history, and the model goes on from the results with no prompt")]
    public void HistoryWithCalls()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [
                new(ChatRole.User, "Weather in Taipei?"),
                new(ChatRole.Assistant, [new TextContent("Let me check."), new FunctionCallContent("c1", "get_weather", new Dictionary<string, object?> { ["city"] = "Taipei" })]),
                new(ChatRole.Tool, [new FunctionResultContent("c1", "Sunny")]),
            ],
            new ChatOptions { Tools = [s_weather] });

        Assert.Equal(string.Empty, request.Prompt);
        Assert.Equal([BridgeTurn.User, BridgeTurn.Assistant, BridgeTurn.ToolCalls, BridgeTurn.ToolOutput], request.History.Select(t => t.Role));
        var call = Assert.Single(request.History[2].Calls!);
        Assert.Equal(("c1", "get_weather"), (call.Id, call.Name));
        Assert.Equal("Taipei", JsonNode.Parse(call.Arguments)!["city"]!.GetValue<string>());
        Assert.Equal(new BridgeTurn(BridgeTurn.ToolOutput, "Sunny", CallId: "c1", ToolName: "get_weather"), request.History[3]);
    }

    [Fact(DisplayName = "A result that is not text is sent as JSON, and a result with no call before it is rejected")]
    public void Results()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [
                new(ChatRole.User, "Hi"),
                new(ChatRole.Assistant, [new FunctionCallContent("c1", "count")]),
                new(ChatRole.Tool, [new FunctionResultContent("c1", 42)]),
            ],
            null);

        Assert.Equal("42", request.History[^1].Text);
        Assert.Equal("{}", request.History[^2].Calls![0].Arguments);
        Assert.Throws<ArgumentException>(() => AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, "Hi"), new(ChatRole.Tool, [new FunctionResultContent("nope", "x")])], null));
    }

    [Fact(DisplayName = "Calls the model makes end the response as function calls, after any text it gave")]
    public async Task ResponseWithCalls()
    {
        var calls = """[{"id":"call_1","name":"get_weather","arguments":"{\"city\":\"Taipei\"}"},{"id":"call_2","name":"get_time","arguments":"{}"}]""";
        using var client = new AppleIntelligenceChatClient(new ScriptedBridge(BridgeStatus.ToolCalls, calls, "Checking."));

        var response = await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Weather?")], new ChatOptions { Tools = [s_weather, s_time] }, Ct);

        Assert.Equal(ChatFinishReason.ToolCalls, response.FinishReason);
        Assert.Equal("Checking.", response.Text);
        var functionCalls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        Assert.Equal(["call_1", "call_2"], functionCalls.Select(c => c.CallId));
        Assert.Equal("get_weather", functionCalls[0].Name);
        Assert.Equal("Taipei", ((JsonElement)functionCalls[0].Arguments!["city"]!).GetString());
        Assert.Empty(functionCalls[1].Arguments!);
    }

    [Fact(DisplayName = "A JSON format with a schema is sent prepared, and the response is the model's JSON")]
    public async Task StructuredResponse()
    {
        var format = ChatResponseFormat.ForJsonSchema(
            JsonDocument.Parse("""{"type":"object","properties":{"title":{"type":"string"}},"required":["title"]}""").RootElement, "Heading");
        var bridge = new ScriptedBridge("""{"title":"Hello"}""");
        using var client = new AppleIntelligenceChatClient(bridge);

        var response = await client.GetResponseAsync([new ChatMessage(ChatRole.User, "A title?")], new ChatOptions { ResponseFormat = format }, Ct);

        Assert.Equal("""{"title":"Hello"}""", response.Text);
        Assert.Equal(["title"], JsonNode.Parse(bridge.LastRequest!.Schema!)!["x-order"]!.AsArray().Select(n => n!.GetValue<string>()));
    }

    [Fact(DisplayName = "Nullable types, anyOf, definitions and patterns become what the framework reads")]
    public void PreparesSchema()
    {
        var prepared = JsonNode.Parse(FoundationModelsSchema.Prepare(JsonDocument.Parse("""
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "properties": {
                "count": { "type": ["integer", "null"] },
                "name": { "anyOf": [{ "type": "string", "pattern": "^a" }, { "type": "null" }] },
                "either": { "anyOf": [{ "type": "string" }, { "type": "integer" }] },
                "color": { "enum": ["red", "green"] },
                "owner": { "$ref": "#/$defs/Person" }
              },
              "$defs": { "Person": { "type": "object", "properties": { "zeta": { "type": "string" }, "alpha": { "type": "string" } } } }
            }
            """).RootElement, "the test"))!;
        var properties = prepared["properties"]!;

        Assert.Null(prepared["$schema"]);
        Assert.Equal("integer", properties["count"]!["type"]!.GetValue<string>());
        Assert.Equal("string", properties["name"]!["type"]!.GetValue<string>());
        Assert.Null(properties["name"]!["pattern"]);
        Assert.Null(properties["name"]!["anyOf"]);
        Assert.Equal(2, properties["either"]!["anyOf"]!.AsArray().Count);
        Assert.False(string.IsNullOrEmpty(properties["either"]!["title"]!.GetValue<string>()));
        Assert.Equal("string", properties["color"]!["type"]!.GetValue<string>());
        Assert.Equal("Person", prepared["$defs"]!["Person"]!["title"]!.GetValue<string>());
        Assert.Equal(["zeta", "alpha"], prepared["$defs"]!["Person"]!["x-order"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(["count", "name", "either", "color", "owner"], prepared["x-order"]!.AsArray().Select(n => n!.GetValue<string>()));
    }

    [Fact(DisplayName = "Every property of every object is required, in arrays and definitions too, except references")]
    public void RequiresEveryProperty()
    {
        var prepared = JsonNode.Parse(FoundationModelsSchema.Prepare(JsonDocument.Parse("""
            {
              "type": "object",
              "properties": {
                "edits": { "type": "array", "items": { "type": "object", "properties": { "original": { "type": "string" }, "replacement": { "type": "string" } } } },
                "owner": { "$ref": "#/$defs/Person" },
                "note": { "type": "string" }
              },
              "required": ["edits"],
              "$defs": { "Person": { "type": "object", "properties": { "name": { "type": ["string", "null"] } } } }
            }
            """).RootElement, "the test"))!;

        static IEnumerable<string> Required(JsonNode node) => node["required"]!.AsArray().Select(n => n!.GetValue<string>());
        Assert.Equal(["edits", "note"], Required(prepared));
        Assert.Equal(["original", "replacement"], Required(prepared["properties"]!["edits"]!["items"]!));
        Assert.Equal(["name"], Required(prepared["$defs"]!["Person"]!));
    }

    [Fact(DisplayName = "A property that refers to a schema keeps what the input said, so a type that refers to itself can end")]
    public void KeepsReferencesAsGiven()
    {
        var schema = AIJsonUtilities.CreateJsonSchema(typeof(LinkedNode));
        var prepared = JsonNode.Parse(FoundationModelsSchema.Prepare(schema, "the test"))!;

        static IEnumerable<string> Required(JsonNode node) => node["required"]!.AsArray().Select(n => n!.GetValue<string>());
        Assert.Equal(["value"], Required(prepared));
        Assert.Equal(["value"], Required(prepared["properties"]!["next"]!));
    }

    private sealed class LinkedNode
    {
        public string Value { get; set; } = string.Empty;

        public LinkedNode? Next { get; set; }
    }

    [Theory(DisplayName = "What the framework cannot express is refused rather than guessed at")]
    [InlineData("""{"type":"object","properties":{"x":{"oneOf":[{"type":"string"},{"type":"integer"}]}}}""")]
    [InlineData("""{"type":"object","properties":{"x":{"allOf":[{"type":"string"}]}}}""")]
    [InlineData("""{"type":"object","properties":{"x":{}}}""")]
    [InlineData("""{"type":"object","properties":{"x":{"type":["string","integer"]}}}""")]
    [InlineData("""{"type":"object","properties":{"x":{"enum":[1,2]}}}""")]
    [InlineData("""[1]""")]
    public void RefusesSchema(string schema) =>
        Assert.Throws<NotSupportedException>(() => FoundationModelsSchema.Prepare(JsonDocument.Parse(schema).RootElement, "the test"));
}
