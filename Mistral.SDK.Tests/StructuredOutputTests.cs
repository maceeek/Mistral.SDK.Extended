using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using AIChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace Mistral.SDK.Tests;

[TestClass]
public sealed class StructuredOutputTests
{
    private const string CompletionResponse =
        """{"id":"chat-1","object":"chat.completion","created":1,"model":"test-model","choices":[{"index":0,"message":{"role":"assistant","content":"{\"result\":\"ok\"}"},"finish_reason":"stop"}]}""";

    [TestMethod]
    public async Task JsonSchemaResponseFormatIsSerializedForMistral()
    {
        using JsonDocument schemaDocument = JsonDocument.Parse(
            """{"type":"object","properties":{"result":{"type":"string"}},"required":["result"],"additionalProperties":false}""");
        ChatResponseFormat responseFormat = ChatResponseFormat.ForJsonSchema(
            schemaDocument.RootElement.Clone(),
            schemaName: "test_result",
            schemaDescription: "A test result.");
        using var handler = new CapturingResponseHandler(CompletionResponse);
        using var httpClient = new HttpClient(handler);
        using var mistralClient = new MistralClient("test-api-key", httpClient);
        IChatClient chatClient = mistralClient.Completions;

        await chatClient.GetResponseAsync(
            [new AIChatMessage(ChatRole.User, "Return a result")],
            new ChatOptions { ModelId = "test-model", ResponseFormat = responseFormat });

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement serializedFormat = request.RootElement.GetProperty("response_format");
        JsonElement serializedSchema = serializedFormat.GetProperty("json_schema");

        Assert.AreEqual("json_schema", serializedFormat.GetProperty("type").GetString());
        Assert.AreEqual("test_result", serializedSchema.GetProperty("name").GetString());
        Assert.AreEqual("A test result.", serializedSchema.GetProperty("description").GetString());
        Assert.IsTrue(serializedSchema.GetProperty("strict").GetBoolean());
        Assert.AreEqual("object", serializedSchema.GetProperty("schema").GetProperty("type").GetString());
        Assert.AreEqual(
            "string",
            serializedSchema.GetProperty("schema").GetProperty("properties").GetProperty("result").GetProperty("type").GetString());
    }

    [TestMethod]
    public async Task TypedResponseGeneratesJsonSchemaAndDeserializesResult()
    {
        using var handler = new CapturingResponseHandler(CompletionResponse);
        using var httpClient = new HttpClient(handler);
        using var mistralClient = new MistralClient("test-api-key", httpClient);
        IChatClient chatClient = mistralClient.Completions;

        var response = await chatClient.GetResponseAsync<TestResult>(
            [new AIChatMessage(ChatRole.User, "Return a result")],
            new ChatOptions { ModelId = "test-model" },
            useJsonSchemaResponseFormat: true);

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement serializedFormat = request.RootElement.GetProperty("response_format");

        Assert.AreEqual("json_schema", serializedFormat.GetProperty("type").GetString());
        Assert.AreEqual("TestResult", serializedFormat.GetProperty("json_schema").GetProperty("name").GetString());
        Assert.AreEqual("ok", response.Result.Result);
    }

    [TestMethod]
    public async Task JsonResponseFormatKeepsJsonObjectPayload()
    {
        using var handler = new CapturingResponseHandler(CompletionResponse);
        using var httpClient = new HttpClient(handler);
        using var mistralClient = new MistralClient("test-api-key", httpClient);
        IChatClient chatClient = mistralClient.Completions;

        await chatClient.GetResponseAsync(
            [new AIChatMessage(ChatRole.User, "Return JSON")],
            new ChatOptions { ModelId = "test-model", ResponseFormat = ChatResponseFormat.Json });

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement serializedFormat = request.RootElement.GetProperty("response_format");

        Assert.AreEqual("json_object", serializedFormat.GetProperty("type").GetString());
        Assert.IsFalse(serializedFormat.TryGetProperty("json_schema", out _));
    }

    private sealed class CapturingResponseHandler(string responseBody) : HttpMessageHandler
    {
        public string RequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
                RequestMessage = request,
            };
        }
    }

    private sealed class TestResult
    {
        [JsonPropertyName("result")]
        public required string Result { get; init; }
    }
}
