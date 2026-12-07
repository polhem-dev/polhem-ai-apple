using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Polhem.AI.Apple.Interop;

namespace Polhem.AI.Apple.UnitTests;

/// <summary>Pictures and text files in user messages: how the client sends them and what it refuses.</summary>
public class AttachmentTests
{
    private static readonly byte[] s_pngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static DataContent Png() => new(s_pngBytes, "image/png");

    private static DataContent TextFile(string text, string mediaType = "text/markdown", string? name = "notes.md") =>
        new(Encoding.UTF8.GetBytes(text), mediaType) { Name = name };

    [Fact(DisplayName = "A picture in the last user message goes with the prompt")]
    public void Picture_GoesWithThePrompt()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, [new TextContent("What is this?"), Png()])], null);

        Assert.Equal("What is this?", request.Prompt);
        var picture = Assert.Single(request.PromptAttachments!);
        Assert.Equal("image/png", picture.MediaType);
        Assert.Equal(s_pngBytes, picture.Data.ToArray());
        Assert.True(request.HasPictures);
    }

    [Fact(DisplayName = "A user message with only a picture is a prompt with no text")]
    public void PictureOnly_IsAPromptWithoutText()
    {
        var request = AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, [Png()])], null);

        Assert.Equal(string.Empty, request.Prompt);
        Assert.Single(request.PromptAttachments!);
    }

    [Fact(DisplayName = "A picture in an earlier user message stays with its turn in the history")]
    public void Picture_StaysInTheHistory()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [
                new(ChatRole.User, [Png()]),
                new(ChatRole.Assistant, "A picture."),
                new(ChatRole.User, "What colour was it?"),
            ],
            null);

        var turn = request.History[0];
        Assert.Equal(BridgeTurn.User, turn.Role);
        Assert.Equal(string.Empty, turn.Text);
        Assert.Single(turn.Attachments!);
        Assert.Null(request.PromptAttachments);
        Assert.True(request.HasPictures);
    }

    [Fact(DisplayName = "Pictures in assistant messages are left out")]
    public void AssistantPicture_IsLeftOut()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.Assistant, [Png()]), new(ChatRole.User, "Hi")], null);

        Assert.Empty(request.History);
        Assert.False(request.HasPictures);
    }

    [Fact(DisplayName = "A text file is sent as text in a file element, in its place in the message")]
    public void TextFile_IsSentAsText()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, [new TextContent("Summarize "), new TextContent("this:"), TextFile("# Title\nBody"), new TextContent("Briefly.")])],
            null);

        Assert.Equal("Summarize this:\n\n<file name=\"notes.md\">\n# Title\nBody\n</file>\n\nBriefly.", request.Prompt);
        Assert.Null(request.PromptAttachments);
    }

    [Fact(DisplayName = "JSON is a text file, a byte order mark is dropped and the name is escaped")]
    public void TextFile_JsonBomAndName()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("{}")).ToArray();
        var file = new DataContent(bytes, "application/json; charset=utf-8") { Name = "a\"<b>.json" };

        var request = AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, [file])], null);

        Assert.Equal("<file name=\"a&quot;&lt;b&gt;.json\">\n{}\n</file>", request.Prompt);
    }

    [Fact(DisplayName = "A text file that is not UTF-8 is rejected")]
    public void TextFile_NotUtf8_IsRejected()
    {
        var file = new DataContent(new byte[] { 0xFF, 0xFE, 0x41 }, "text/plain") { Name = "a.txt" };

        Assert.Throws<ArgumentException>(() => AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, [file])], null));
    }

    [Fact(DisplayName = "Files the model cannot read and pictures by URL are not supported")]
    public void OtherFiles_AreNotSupported()
    {
        Assert.Throws<NotSupportedException>(() => AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, [new TextContent("Read"), new DataContent(new byte[] { 0x25, 0x50 }, "application/pdf")])], null));
        Assert.Throws<NotSupportedException>(() => AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, [new UriContent("https://example.com/a.png", "image/png")])], null));
    }

    [Fact(DisplayName = "A picture is refused when the call is made if the model does not read pictures")]
    public async Task Picture_WithoutSupport_IsRefused()
    {
        var bridge = new ScriptedBridge("Hi") { ImagesSupported = false };
        using var client = new AppleIntelligenceChatClient(bridge);

        Assert.False(client.SupportsImages());
        Assert.Throws<NotSupportedException>(() => client.GetStreamingResponseAsync([new(ChatRole.User, [Png()])]));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.GetResponseAsync([new(ChatRole.User, [Png()])]));
        Assert.Null(bridge.LastRequest);

        var response = await client.GetResponseAsync([new(ChatRole.User, [TextFile("text")])]);
        Assert.Equal("Hi", response.Text);
    }

    [Fact(DisplayName = "A picture reaches the model when it reads pictures")]
    public async Task Picture_WithSupport_IsSent()
    {
        var bridge = new ScriptedBridge("A PNG.");
        using var client = new AppleIntelligenceChatClient(bridge);

        Assert.True(client.SupportsImages());
        var response = await client.GetResponseAsync([new(ChatRole.User, [new TextContent("What is it?"), Png()])]);

        Assert.Equal("A PNG.", response.Text);
        Assert.Single(bridge.LastRequest!.PromptAttachments!);
    }

    [Fact(DisplayName = "The request JSON carries pictures in base64 under the names the bridge reads, and leaves them out when there are none")]
    public void Json_CarriesPicturesInBase64()
    {
        var request = AppleIntelligenceChatClient.CreateRequest(
            [new(ChatRole.User, [Png()]), new(ChatRole.Assistant, "A picture."), new(ChatRole.User, [new TextContent("And this?"), Png()])],
            null);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(request, BridgeJsonContext.Default.BridgeRequest));
        var root = json.RootElement;
        var base64 = Convert.ToBase64String(s_pngBytes);
        Assert.Equal(base64, root.GetProperty("promptAttachments")[0].GetProperty("data").GetString());
        Assert.Equal("image/png", root.GetProperty("promptAttachments")[0].GetProperty("mediaType").GetString());
        Assert.Equal(base64, root.GetProperty("history")[0].GetProperty("attachments")[0].GetProperty("data").GetString());
        Assert.False(root.GetProperty("history")[1].TryGetProperty("attachments", out _));

        var textOnly = AppleIntelligenceChatClient.CreateRequest([new(ChatRole.User, "Hi")], null);
        using var plain = JsonDocument.Parse(JsonSerializer.Serialize(textOnly, BridgeJsonContext.Default.BridgeRequest));
        Assert.False(plain.RootElement.TryGetProperty("promptAttachments", out _));
    }
}
