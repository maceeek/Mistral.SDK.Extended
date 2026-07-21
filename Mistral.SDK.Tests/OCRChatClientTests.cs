using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Mistral.SDK.DTOs;

namespace Mistral.SDK.Tests;

[TestClass]
public sealed class OCRChatClientTests
{
    private const string ResponseBody =
        """{"pages":[{"index":0,"markdown":"First page","images":[],"dimensions":{"dpi":200,"height":1000,"width":800}},{"index":1,"markdown":"Second page","images":[],"dimensions":{"dpi":200,"height":1000,"width":800}}],"model":"mistral-ocr-latest","usage_info":{"pages_processed":2}}""";

    [TestMethod]
    public void AsIChatClientReturnsCompletionsEndpoint()
    {
        using var client = new MistralClient("test-api-key");

        IChatClient chatClient = client.AsIChatClient();

        Assert.AreSame(client.Completions, chatClient);
        Assert.IsFalse(client.UseOcrEndpoint);
    }

    [TestMethod]
    public async Task OCRModeRoutesDataContentAndReturnsMarkdownResponse()
    {
        using var handler = new CapturingResponseHandler(ResponseBody);
        using var httpClient = new HttpClient(handler);
        using var client = new MistralClient("test-api-key", httpClient)
        {
            UseOcrEndpoint = true,
        };
        IChatClient chatClient = client.AsIChatClient();
        var message = new Microsoft.Extensions.AI.ChatMessage(ChatRole.User,
        [
            new TextContent("Extract this document"),
            new DataContent(new byte[] { 1, 2, 3 }, "application/pdf"),
        ]);

        ChatResponse response = await chatClient.GetResponseAsync([message]);

        Assert.AreEqual("/v1/ocr", handler.RequestUri?.AbsolutePath);
        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement root = request.RootElement;
        JsonElement document = root.GetProperty("document");
        Assert.AreEqual(ModelDefinitions.MistralOCR, root.GetProperty("model").GetString());
        Assert.AreEqual("document_url", document.GetProperty("type").GetString());
        Assert.AreEqual("data:application/pdf;base64,AQID", document.GetProperty("document_url").GetString());
        Assert.AreEqual($"First page{Environment.NewLine}{Environment.NewLine}Second page", response.Text);
        Assert.AreEqual(ModelDefinitions.MistralOCR, response.ModelId);
        Assert.AreEqual(ChatFinishReason.Stop, response.FinishReason);
        Assert.IsInstanceOfType<OCRResponse>(response.RawRepresentation);
    }

    [TestMethod]
    public async Task OCRModeAcceptsUriContentThroughStreamingInterface()
    {
        using var handler = new CapturingResponseHandler(ResponseBody);
        using var httpClient = new HttpClient(handler);
        using var client = new MistralClient("test-api-key", httpClient)
        {
            UseOcrEndpoint = true,
        };
        IChatClient chatClient = client.AsIChatClient();
        var message = new Microsoft.Extensions.AI.ChatMessage(ChatRole.User,
        [
            new UriContent(new Uri("https://example.com/image.png"), "image/png"),
        ]);
        var updates = new List<ChatResponseUpdate>();

        await foreach (ChatResponseUpdate update in chatClient.GetStreamingResponseAsync([message]))
        {
            updates.Add(update);
        }

        Assert.AreEqual(1, updates.Count);
        Assert.AreEqual("First page" + Environment.NewLine + Environment.NewLine + "Second page", updates[0].Text);
        Assert.AreEqual(ChatRole.Assistant, updates[0].Role);
        Assert.AreEqual(ChatFinishReason.Stop, updates[0].FinishReason);
        using JsonDocument request = JsonDocument.Parse(handler.RequestBody);
        JsonElement document = request.RootElement.GetProperty("document");
        Assert.AreEqual("image_url", document.GetProperty("type").GetString());
        Assert.AreEqual("https://example.com/image.png", document.GetProperty("image_url").GetString());
    }

    [TestMethod]
    public async Task OCRModeRejectsRequestsWithoutDocumentContent()
    {
        using var client = new MistralClient("test-api-key")
        {
            UseOcrEndpoint = true,
        };
        IChatClient chatClient = client.AsIChatClient();

        ArgumentException exception = await Assert.ThrowsExceptionAsync<ArgumentException>(
            () => chatClient.GetResponseAsync("There is no document in this message"));

        StringAssert.Contains(exception.Message, "DataContent or UriContent");
    }

    private sealed class CapturingResponseHandler(string responseBody) : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        public string RequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
                RequestMessage = request,
            };
        }
    }
}
