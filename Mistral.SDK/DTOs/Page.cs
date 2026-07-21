using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Mistral.SDK.DTOs
{
    /// <summary>
    /// Contains the OCR output for a single page.
    /// </summary>
    public class Page
    {
        /// <summary>
        /// Gets or sets the zero-based page index.
        /// </summary>
        [JsonPropertyName("index")]
        public int Index { get; set; }

        /// <summary>
        /// Gets or sets the page content as Markdown.
        /// </summary>
        [JsonPropertyName("markdown")]
        public string Markdown { get; set; }

        /// <summary>
        /// Gets or sets the images extracted from the page.
        /// </summary>
        [JsonPropertyName("images")]
        public List<Image> Images { get; set; }

        /// <summary>
        /// Gets or sets the page dimensions.
        /// </summary>
        [JsonPropertyName("dimensions")]
        public Dimensions Dimensions { get; set; }
    }
}
