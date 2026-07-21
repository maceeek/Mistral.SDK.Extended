using System.Text.Json.Serialization;

namespace Mistral.SDK.DTOs
{
    /// <summary>
    /// Defines a request to the Mistral OCR API.
    /// </summary>
    public class OCRRequest
    {
        /// <summary>
        /// Gets or sets the OCR model to use.
        /// </summary>
        [JsonPropertyName("model")]
        public string Model { get; set; }

        /// <summary>
        /// Gets or sets the document or image to process.
        /// </summary>
        [JsonPropertyName("document")]
        public Document Document { get; set; }

        /// <summary>
        /// Gets or sets whether extracted images should contain base64 data.
        /// </summary>
        [JsonPropertyName("include_image_base64")]
        public bool IncludeImageBase64 { get; set; }
    }
}
