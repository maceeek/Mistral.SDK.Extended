using System.Text.Json.Serialization;

namespace Mistral.SDK.DTOs
{
    /// <summary>
    /// Identifies the image or document to process with OCR.
    /// </summary>
    public class Document
    {
        /// <summary>
        /// Gets or sets the source type, either <c>document_url</c> or <c>image_url</c>.
        /// </summary>
        [JsonPropertyName("type")]
        public string Type { get; set; }

        /// <summary>
        /// Gets or sets a public URL or data URI for a document.
        /// </summary>
        [JsonPropertyName("document_url")]
        public string DocumentUrl { get; set; }

        /// <summary>
        /// Gets or sets a public URL or data URI for an image.
        /// </summary>
        [JsonPropertyName("image_url")]
        public string ImageUrl { get; set; }
    }
}
