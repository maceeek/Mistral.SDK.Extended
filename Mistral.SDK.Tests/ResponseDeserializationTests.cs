using System.Net;
using System.Text;
using System.Text.Json;
using Mistral.SDK.DTOs;

namespace Mistral.SDK.Tests;

[TestClass]
public sealed class ResponseDeserializationTests
{
    private const string ReasoningResponseBody =
        """{"id":"chat-1","object":"chat.completion","created":1,"model":"magistral-medium-latest","choices":[{"index":0,"message":{"role":"assistant","content":[{"type":"thinking","thinking":[{"type":"text","text":"Let me think about this..."}]},{"type":"text","text":"Here is my response."}]},"finish_reason":"stop"}]}""";

    [TestMethod]
    public async Task CompletionResponseIsDeserializedFromContentStream()
    {
        using var client = CreateClient(
            """{"id":"chat-1","object":"chat.completion","created":1,"model":"test-model","choices":[],"usage":{"prompt_tokens":1,"completion_tokens":2,"total_tokens":3}}""");

        var response = await client.Completions.GetCompletionAsync(
            new ChatCompletionRequest("test-model", [new ChatMessage(ChatMessage.RoleEnum.User, "Hello")]));

        Assert.AreEqual("chat-1", response.Id);
        Assert.AreEqual(3, response.Usage.TotalTokens);
    }

    [TestMethod]
    public async Task ToolCallsFinishReasonIsDeserializedAndExposedThroughIChatClient()
    {
        using var client = CreateClient(
            """{"id":"chat-1","object":"chat.completion","created":1,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":null,"tool_calls":[]},"finish_reason":"tool_calls"}]}""");
        Microsoft.Extensions.AI.IChatClient chatClient = client.Completions;

        Microsoft.Extensions.AI.ChatResponse response = await chatClient.GetResponseAsync(
            [new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, "Call a tool")],
            new Microsoft.Extensions.AI.ChatOptions { ModelId = "test-model" });

        Assert.AreEqual(Microsoft.Extensions.AI.ChatFinishReason.ToolCalls, response.FinishReason);
        var rawResponse = (ChatCompletionResponse)response.RawRepresentation!;
        Assert.AreEqual(Choice.FinishReasonEnum.ToolCalls, rawResponse.Choices[0].FinishReason);
    }

    [TestMethod]
    public async Task ModelResponseIsDeserializedFromContentStream()
    {
        using var client = CreateClient(
            """{"object":"list","data":[{"id":"model-1","object":"model","created":1,"owned_by":"mistral"}]}""");

        var response = await client.Models.GetModelsAsync();

        Assert.AreEqual(1, response.Data.Count);
        Assert.AreEqual("model-1", response.Data[0].Id);
    }

    [TestMethod]
    public async Task EmbeddingResponseIsDeserializedFromContentStream()
    {
        using var client = CreateClient(
            """{"id":"embedding-1","object":"list","data":[{"object":"embedding","embedding":[0.25],"index":0}],"model":"embed-model","usage":{"prompt_tokens":1,"completion_tokens":0,"total_tokens":1}}""");

        var response = await client.Embeddings.GetEmbeddingsAsync(
            new EmbeddingRequest("embed-model", ["Hello"], EmbeddingRequest.EncodingFormatEnum.Float));

        Assert.AreEqual(1, response.Data.Count);
        Assert.AreEqual(0.25m, response.Data[0].Embedding[0]);
    }

    [TestMethod]
    public async Task StreamingResponseIsDeserializedDirectlyFromEventData()
    {
        const string responseBody = """
            data: {"id":"chat-1","object":"chat.completion.chunk","created":1,"model":"test-model","choices":[{"index":0,"delta":{"content":"Hello"},"finish_reason":"stop"}],"usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":2}}

            data: [DONE]

            """;
        using var client = CreateClient(responseBody, "text/event-stream");
        var responses = new List<ChatCompletionResponse>();

        await foreach (var response in client.Completions.StreamCompletionAsync(
                           new ChatCompletionRequest("test-model", [new ChatMessage(ChatMessage.RoleEnum.User, "Hello")])))
        {
            responses.Add(response);
        }

        Assert.AreEqual(1, responses.Count);
        Assert.AreEqual("Hello", responses[0].Choices[0].Delta.Content);
    }

    [TestMethod]
    public async Task StreamingToolCallsFinishReasonIsExposedThroughIChatClient()
    {
        const string responseBody = """
            data: {"id":"chat-1","object":"chat.completion.chunk","created":1,"model":"test-model","choices":[{"index":0,"delta":{"role":"assistant","content":null,"tool_calls":[]},"finish_reason":"tool_calls"}]}

            data: [DONE]

            """;
        using var client = CreateClient(responseBody, "text/event-stream");
        Microsoft.Extensions.AI.IChatClient chatClient = client.Completions;
        var updates = new List<Microsoft.Extensions.AI.ChatResponseUpdate>();

        await foreach (Microsoft.Extensions.AI.ChatResponseUpdate update in chatClient.GetStreamingResponseAsync(
                           [new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, "Call a tool")],
                           new Microsoft.Extensions.AI.ChatOptions { ModelId = "test-model" }))
        {
            updates.Add(update);
        }

        Assert.AreEqual(1, updates.Count);
        Assert.AreEqual(Microsoft.Extensions.AI.ChatFinishReason.ToolCalls, updates[0].FinishReason);
        var rawResponse = (ChatCompletionResponse)updates[0].RawRepresentation!;
        Assert.AreEqual(Choice.FinishReasonEnum.ToolCalls, rawResponse.Choices[0].FinishReason);
    }

    [TestMethod]
    public async Task ReasoningCompletionPreservesArrayContentAndUnknownChunkProperties()
    {
        using var client = CreateClient(ReasoningResponseBody);

        ChatCompletionResponse response = await client.Completions.GetCompletionAsync(
            new ChatCompletionRequest("magistral-medium-latest", [new ChatMessage(ChatMessage.RoleEnum.User, "Think")]));
        ChatMessage message = response.Choices[0].Message;

        using JsonDocument content = JsonDocument.Parse(message.Content);
        Assert.AreEqual(JsonValueKind.Array, content.RootElement.ValueKind);
        Assert.AreEqual("Here is my response.", content.RootElement[1].GetProperty("text").GetString());
        Assert.IsNotNull(message.ContentChunks);
        Assert.AreEqual(2, message.ContentChunks.Count);
        Assert.AreEqual("thinking", message.ContentChunks[0].Type);
        Assert.IsTrue(message.ContentChunks[0].AdditionalProperties.ContainsKey("thinking"));

        string serialized = JsonSerializer.Serialize(message);
        using JsonDocument roundTrip = JsonDocument.Parse(serialized);
        Assert.AreEqual(
            "Let me think about this...",
            roundTrip.RootElement.GetProperty("content")[0].GetProperty("thinking")[0].GetProperty("text").GetString());
    }

    [TestMethod]
    public async Task ReasoningCompletionIsExposedThroughIChatClient()
    {
        using var client = CreateClient(ReasoningResponseBody);
        Microsoft.Extensions.AI.IChatClient chatClient = client.Completions;

        Microsoft.Extensions.AI.ChatResponse response = await chatClient.GetResponseAsync(
            [new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, "Think")],
            new Microsoft.Extensions.AI.ChatOptions { ModelId = "magistral-medium-latest" });

        Assert.AreEqual("Here is my response.", response.Text);
        var reasoning = response.Messages[0].Contents.OfType<Microsoft.Extensions.AI.TextReasoningContent>().Single();
        Assert.AreEqual("Let me think about this...", reasoning.Text);
        Assert.IsInstanceOfType<ChatMessageContentChunk>(reasoning.RawRepresentation);
    }

    [TestMethod]
    public async Task ReasoningStreamingResponseIsExposedThroughIChatClient()
    {
        const string responseBody = """
            data: {"id":"chat-1","object":"chat.completion.chunk","created":1,"model":"magistral-medium-latest","choices":[{"index":0,"delta":{"role":"assistant","content":[{"type":"thinking","thinking":[{"type":"text","text":"Thinking"},{"type":"text","text":"..."}]}]},"finish_reason":null}]}

            data: {"id":"chat-1","object":"chat.completion.chunk","created":1,"model":"magistral-medium-latest","choices":[{"index":0,"delta":{"content":[{"type":"text","text":"Ans"}]},"finish_reason":null}]}

            data: {"id":"chat-1","object":"chat.completion.chunk","created":1,"model":"magistral-medium-latest","choices":[{"index":0,"delta":{"content":"wer"},"finish_reason":"stop"}]}

            data: [DONE]

            """;
        using var client = CreateClient(responseBody, "text/event-stream");
        Microsoft.Extensions.AI.IChatClient chatClient = client.Completions;
        var updates = new List<Microsoft.Extensions.AI.ChatResponseUpdate>();

        await foreach (Microsoft.Extensions.AI.ChatResponseUpdate update in chatClient.GetStreamingResponseAsync(
                           [new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, "Think")],
                           new Microsoft.Extensions.AI.ChatOptions { ModelId = "magistral-medium-latest" }))
        {
            updates.Add(update);
        }

        Assert.AreEqual("Answer", string.Concat(updates.Select(update => update.Text)));
        var reasoning = updates.SelectMany(update => update.Contents).OfType<Microsoft.Extensions.AI.TextReasoningContent>().Single();
        Assert.AreEqual("Thinking...", reasoning.Text);
    }

    [TestMethod]
    public async Task UnknownResponseChunkIsPreservedWithoutAddingText()
    {
        using var client = CreateClient(
            """{"id":"chat-1","object":"chat.completion","created":1,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":[{"type":"reference","reference_ids":[1]},{"type":"text","text":"Answer"}]},"finish_reason":"stop"}]}""");
        Microsoft.Extensions.AI.IChatClient chatClient = client.Completions;

        Microsoft.Extensions.AI.ChatResponse response = await chatClient.GetResponseAsync(
            [new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, "Hello")],
            new Microsoft.Extensions.AI.ChatOptions { ModelId = "test-model" });

        Assert.AreEqual("Answer", response.Text);
        var chunk = (ChatMessageContentChunk)response.Messages[0].Contents[0].RawRepresentation!;
        Assert.AreEqual("reference", chunk.Type);
        Assert.IsTrue(chunk.AdditionalProperties.ContainsKey("reference_ids"));
    }

    [TestMethod]
    public async Task ReasoningStreamingResponsePreservesArrayContent()
    {
        const string responseBody = """
            data: {"id":"chat-1","object":"chat.completion.chunk","created":1,"model":"magistral-medium-latest","choices":[{"index":0,"delta":{"role":"assistant","content":[{"type":"thinking","thinking":[{"type":"text","text":"Thinking..."}]},{"type":"text","text":"Answer"}]},"finish_reason":"stop"}]}

            data: [DONE]

            """;
        using var client = CreateClient(responseBody, "text/event-stream");
        var responses = new List<ChatCompletionResponse>();

        await foreach (ChatCompletionResponse response in client.Completions.StreamCompletionAsync(
                           new ChatCompletionRequest("magistral-medium-latest", [new ChatMessage(ChatMessage.RoleEnum.User, "Think")])))
        {
            responses.Add(response);
        }

        Assert.AreEqual(1, responses.Count);
        ChatMessage delta = responses[0].Choices[0].Delta;
        using JsonDocument content = JsonDocument.Parse(delta.Content);
        Assert.AreEqual(JsonValueKind.Array, content.RootElement.ValueKind);
        Assert.AreEqual("Answer", content.RootElement[1].GetProperty("text").GetString());
        Assert.IsNotNull(delta.ContentChunks);
        Assert.AreEqual(2, delta.ContentChunks.Count);
    }

    [TestMethod]
    public void NullMessageContentRoundTripsAsNull()
    {
        ChatMessage? message = JsonSerializer.Deserialize<ChatMessage>(
            """{"role":"assistant","content":null}""",
            MistralClient.JsonSerializationOptions);

        Assert.IsNotNull(message);
        Assert.IsNull(message.Content);

        using JsonDocument serialized = JsonDocument.Parse(
            JsonSerializer.Serialize(message, MistralClient.JsonSerializationOptions));
        Assert.AreEqual(JsonValueKind.Null, serialized.RootElement.GetProperty("content").ValueKind);
    }

    [TestMethod]
    public void EmptyMessageContentArrayRoundTripsAsArray()
    {
        ChatMessage? message = JsonSerializer.Deserialize<ChatMessage>(
            """{"role":"assistant","content":[]}""",
            MistralClient.JsonSerializationOptions);

        Assert.IsNotNull(message);
        Assert.AreEqual("[]", message.Content);
        Assert.IsNotNull(message.ContentChunks);
        Assert.AreEqual(0, message.ContentChunks.Count);

        using JsonDocument serialized = JsonDocument.Parse(
            JsonSerializer.Serialize(message, MistralClient.JsonSerializationOptions));
        Assert.AreEqual(JsonValueKind.Array, serialized.RootElement.GetProperty("content").ValueKind);
        Assert.AreEqual(0, serialized.RootElement.GetProperty("content").GetArrayLength());
    }

    private static MistralClient CreateClient(string responseBody, string mediaType = "application/json")
    {
        var httpClient = new HttpClient(new StaticResponseHandler(responseBody, mediaType));
        return new MistralClient("test-api-key", httpClient);
    }

    private sealed class StaticResponseHandler(string responseBody, string mediaType) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, mediaType),
                RequestMessage = request,
            });
        }
    }
}
