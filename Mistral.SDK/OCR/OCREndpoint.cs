using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Mistral.SDK.DTOs;

namespace Mistral.SDK.OCR
{
    /// <summary>
    /// Provides access to the Mistral Document AI OCR API.
    /// </summary>
    public class OCREndpoint : EndpointBase
    {
        /// <summary>
        /// Initializes the OCR endpoint for the supplied client.
        /// </summary>
        /// <param name="client">The owning Mistral client.</param>
        internal OCREndpoint(MistralClient client) : base(client) { }

        /// <inheritdoc/>
        protected override string Endpoint => "ocr";

        /// <summary>
        /// Processes a document or image using Mistral OCR.
        /// </summary>
        /// <param name="request">The OCR request.</param>
        /// <param name="cancellationToken">A token that can cancel the request.</param>
        /// <returns>The extracted pages and OCR usage information.</returns>
        public async Task<OCRResponse> GetOCRAsync(
            OCRRequest request,
            CancellationToken cancellationToken = default)
        {
            using var response = await HttpRequestRaw(
                    Url,
                    HttpMethod.Post,
                    request,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

            return await JsonSerializer.DeserializeAsync<OCRResponse>(
                    stream,
                    MistralClient.JsonSerializationOptions,
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
