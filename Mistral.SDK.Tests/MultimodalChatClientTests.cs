using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using AIChatMessage = Microsoft.Extensions.AI.ChatMessage;
using MistralChatMessage = Mistral.SDK.DTOs.ChatMessage;

namespace Mistral.SDK.Tests;

[TestClass]
public sealed class MultimodalChatClientTests
{
    private const string CompletionResponse =
        """{"id":"chat-1","object":"chat.completion","created":1,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":"ok"},"finish_reason":"stop"}]}""";

    [TestMethod]
    public async Task TextOnlyMessageKeepsStringContent()
    {
        using var handler = new CapturingResponseHandler(CompletionResponse);
        using var httpClient = new HttpClient(handler);
        using var mistralClient = new MistralClient("test-api-key", httpClient);
        IChatClient chatClient = mistralClient.Completions;

        await chatClient.GetResponseAsync(
            [new AIChatMessage(ChatRole.User, "Hello")],
            new ChatOptions { ModelId = "test-model" });

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement serializedMessage = request.RootElement.GetProperty("messages")[0];
        JsonElement content = serializedMessage.GetProperty("content");

        Assert.AreEqual("user", serializedMessage.GetProperty("role").GetString());
        Assert.AreEqual(JsonValueKind.String, content.ValueKind);
        Assert.AreEqual("Hello", content.GetString());
    }

    [TestMethod]
    public async Task ImageDataContentIsSerializedAsImageUrlChunk()
    {
        using var handler = new CapturingResponseHandler(CompletionResponse);
        using var httpClient = new HttpClient(handler);
        using var mistralClient = new MistralClient("test-api-key", httpClient);
        IChatClient chatClient = mistralClient.Completions;
        var message = new AIChatMessage(ChatRole.User,
        [
            new TextContent("Describe this image"),
            new DataContent(new byte[] { 1, 2, 3 }, "image/png"),
        ]);

        await chatClient.GetResponseAsync([message], new ChatOptions { ModelId = "test-model" });

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement chunks = request.RootElement.GetProperty("messages")[0].GetProperty("content");

        Assert.AreEqual(JsonValueKind.Array, chunks.ValueKind);
        Assert.AreEqual(2, chunks.GetArrayLength());
        Assert.AreEqual("text", chunks[0].GetProperty("type").GetString());
        Assert.AreEqual("Describe this image", chunks[0].GetProperty("text").GetString());
        Assert.AreEqual("image_url", chunks[1].GetProperty("type").GetString());
        Assert.AreEqual("data:image/png;base64,AQID", chunks[1].GetProperty("image_url").GetString());
        Assert.IsFalse(chunks[1].TryGetProperty("document_url", out _));
    }

    [TestMethod]
    public async Task NonImageDataContentIsSerializedAsDocumentUrlChunk()
    {
        using var handler = new CapturingResponseHandler(CompletionResponse);
        using var httpClient = new HttpClient(handler);
        using var mistralClient = new MistralClient("test-api-key", httpClient);
        IChatClient chatClient = mistralClient.Completions;
        var message = new AIChatMessage(ChatRole.User,
        [
            new TextContent("Summarize this document"),
            new DataContent(new byte[] { 1, 2, 3 }, "application/pdf"),
        ]);

        await chatClient.GetResponseAsync([message], new ChatOptions { ModelId = "test-model" });

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement chunks = request.RootElement.GetProperty("messages")[0].GetProperty("content");

        Assert.AreEqual("document_url", chunks[1].GetProperty("type").GetString());
        Assert.AreEqual("data:application/pdf;base64,AQID", chunks[1].GetProperty("document_url").GetString());
        Assert.IsFalse(chunks[1].TryGetProperty("image_url", out _));
    }

    [TestMethod]
    public async Task ConsecutiveUserMessagesRetainMultimodalChunksWhenMerged()
    {
        using var handler = new CapturingResponseHandler(CompletionResponse);
        using var httpClient = new HttpClient(handler);
        using var mistralClient = new MistralClient("test-api-key", httpClient);
        IChatClient chatClient = mistralClient.Completions;

        await chatClient.GetResponseAsync(
        [
            new AIChatMessage(ChatRole.User, "First message"),
            new AIChatMessage(ChatRole.User,
            [
                new TextContent("Second message"),
                new DataContent(new byte[] { 1, 2, 3 }, "image/png"),
            ]),
        ], new ChatOptions { ModelId = "test-model" });

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement messages = request.RootElement.GetProperty("messages");
        JsonElement chunks = messages[0].GetProperty("content");

        Assert.AreEqual(1, messages.GetArrayLength());
        Assert.AreEqual(3, chunks.GetArrayLength());
        Assert.AreEqual("First message", chunks[0].GetProperty("text").GetString());
        Assert.AreEqual("Second message", chunks[1].GetProperty("text").GetString());
        Assert.AreEqual("image_url", chunks[2].GetProperty("type").GetString());
    }

    [TestMethod]
    public void ContentChunkArrayIsDeserialized()
    {
        const string json =
            """{"role":"user","content":[{"type":"text","text":"Look"},{"type":"image_url","image_url":"data:image/png;base64,AQID"}]}""";

        MistralChatMessage? message = JsonSerializer.Deserialize<MistralChatMessage>(json);

        Assert.IsNotNull(message);
        Assert.AreEqual(MistralChatMessage.RoleEnum.User, message.Role);
        using JsonDocument content = JsonDocument.Parse(message.Content);
        Assert.AreEqual(JsonValueKind.Array, content.RootElement.ValueKind);
        Assert.IsNotNull(message.ContentChunks);
        Assert.AreEqual(2, message.ContentChunks.Count);
        Assert.AreEqual("data:image/png;base64,AQID", message.ContentChunks[1].ImageUrl);
    }

    [TestMethod]
    public async Task StreamingDeltasKeepAssistantRoleWhenRoleIsExplicitOrMissing()
    {
        const string responseBody = """
            data: {"id":"chat-1","object":"chat.completion.chunk","created":1,"model":"test-model","choices":[{"index":0,"delta":{"role":"assistant","content":"Hello"},"finish_reason":null}]}

            data: {"id":"chat-1","object":"chat.completion.chunk","created":1,"model":"test-model","choices":[{"index":0,"delta":{"content":" world"},"finish_reason":"stop"}]}

            data: [DONE]

            """;
        using var handler = new CapturingResponseHandler(responseBody, "text/event-stream");
        using var httpClient = new HttpClient(handler);
        using var mistralClient = new MistralClient("test-api-key", httpClient);
        IChatClient chatClient = mistralClient.Completions;
        var updates = new List<ChatResponseUpdate>();

        await foreach (ChatResponseUpdate update in chatClient.GetStreamingResponseAsync(
                           [new AIChatMessage(ChatRole.User, "Hello")],
                           new ChatOptions { ModelId = "test-model" }))
        {
            updates.Add(update);
        }

        Assert.AreEqual(2, updates.Count);
        Assert.AreEqual(ChatRole.Assistant, updates[0].Role);
        Assert.AreEqual(ChatRole.Assistant, updates[1].Role);
    }

    private sealed class CapturingResponseHandler(string responseBody, string mediaType = "application/json")
        : HttpMessageHandler
    {
        public string RequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, mediaType),
                RequestMessage = request,
            };
        }
    }
}
