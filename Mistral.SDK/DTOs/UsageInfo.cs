using System.Text.Json.Serialization;

namespace Mistral.SDK.DTOs
{
    /// <summary>
    /// Contains usage information for an OCR operation.
    /// </summary>
    public class UsageInfo
    {
        /// <summary>
        /// Gets or sets the number of pages processed.
        /// </summary>
        [JsonPropertyName("pages_processed")]
        public int PagesProcessed { get; set; }

        /// <summary>
        /// Gets or sets the source document size in bytes when reported by the API.
        /// </summary>
        [JsonPropertyName("doc_size_bytes")]
        public int? DocSizeBytes { get; set; }
    }
}
