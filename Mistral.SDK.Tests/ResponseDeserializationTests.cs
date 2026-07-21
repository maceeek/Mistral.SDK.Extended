using System.Net;
using System.Text;
using Mistral.SDK.DTOs;

namespace Mistral.SDK.Tests;

[TestClass]
public sealed class ResponseDeserializationTests
{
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
