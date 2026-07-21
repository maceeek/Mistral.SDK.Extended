using System.Net;
using System.Text;
using System.Text.Json;
using Mistral.SDK.DTOs;

namespace Mistral.SDK.Tests;

[TestClass]
public sealed class OCRTests
{
    private const string ResponseBody =
        """{"pages":[{"index":0,"markdown":"# Hello World","images":[{"id":"img-0","top_left_x":1,"top_left_y":2,"bottom_right_x":3,"bottom_right_y":4,"image_base64":"data:image/png;base64,AQID"}],"dimensions":{"dpi":200,"height":1000,"width":800}}],"model":"mistral-ocr-latest","usage_info":{"pages_processed":1,"doc_size_bytes":1234}}""";

    [DataTestMethod]
    [DataRow("image_url", "image_url", "data:image/png;base64,AQID")]
    [DataRow("document_url", "document_url", "data:application/pdf;base64,AQID")]
    public async Task OCRRequestUsesExpectedPayloadAndDeserializesResponse(
        string sourceType,
        string sourceProperty,
        string sourceUrl)
    {
        using var handler = new CapturingResponseHandler(ResponseBody);
        using var httpClient = new HttpClient(handler);
        using var client = new MistralClient("test-api-key", httpClient);
        var request = new OCRRequest
        {
            Model = ModelDefinitions.MistralOCR,
            Document = new Document
            {
                Type = sourceType,
                ImageUrl = sourceType == "image_url" ? sourceUrl : null,
                DocumentUrl = sourceType == "document_url" ? sourceUrl : null,
            },
            IncludeImageBase64 = false,
        };

        OCRResponse response = await client.OCR.GetOCRAsync(request);

        Assert.AreEqual(HttpMethod.Post, handler.Method);
        Assert.AreEqual("/v1/ocr", handler.RequestUri?.AbsolutePath);
        using JsonDocument requestJson = JsonDocument.Parse(handler.RequestBody);
        JsonElement root = requestJson.RootElement;
        JsonElement document = root.GetProperty("document");
        Assert.AreEqual(ModelDefinitions.MistralOCR, root.GetProperty("model").GetString());
        Assert.AreEqual(sourceType, document.GetProperty("type").GetString());
        Assert.AreEqual(sourceUrl, document.GetProperty(sourceProperty).GetString());
        Assert.IsFalse(document.TryGetProperty(
            sourceProperty == "image_url" ? "document_url" : "image_url",
            out _));
        Assert.IsFalse(root.GetProperty("include_image_base64").GetBoolean());

        Assert.AreEqual(ModelDefinitions.MistralOCR, response.Model);
        Assert.AreEqual(1, response.Pages.Count);
        Assert.AreEqual("# Hello World", response.Pages[0].Markdown);
        Assert.AreEqual(200, response.Pages[0].Dimensions.Dpi);
        Assert.AreEqual("img-0", response.Pages[0].Images[0].Id);
        Assert.AreEqual(1, response.UsageInfo.PagesProcessed);
        Assert.AreEqual(1234, response.UsageInfo.DocSizeBytes);
    }

    private sealed class CapturingResponseHandler(string responseBody) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }

        public Uri? RequestUri { get; private set; }

        public string RequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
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
