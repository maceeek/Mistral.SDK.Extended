using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Mistral.SDK.DTOs
{
    /// <summary>
    /// Contains the result of a Mistral OCR operation.
    /// </summary>
    public class OCRResponse
    {
        /// <summary>
        /// Gets or sets the processed pages.
        /// </summary>
        [JsonPropertyName("pages")]
        public List<Page> Pages { get; set; }

        /// <summary>
        /// Gets or sets the model used for OCR.
        /// </summary>
        [JsonPropertyName("model")]
        public string Model { get; set; }

        /// <summary>
        /// Gets or sets usage information for the operation.
        /// </summary>
        [JsonPropertyName("usage_info")]
        public UsageInfo UsageInfo { get; set; }
    }
}
