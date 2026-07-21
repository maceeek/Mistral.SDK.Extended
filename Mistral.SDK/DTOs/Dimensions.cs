using System.Text.Json.Serialization;

namespace Mistral.SDK.DTOs
{
    /// <summary>
    /// Describes the dimensions of an OCR page.
    /// </summary>
    public class Dimensions
    {
        /// <summary>
        /// Gets or sets the page resolution in dots per inch.
        /// </summary>
        [JsonPropertyName("dpi")]
        public int Dpi { get; set; }

        /// <summary>
        /// Gets or sets the page height.
        /// </summary>
        [JsonPropertyName("height")]
        public int Height { get; set; }

        /// <summary>
        /// Gets or sets the page width.
        /// </summary>
        [JsonPropertyName("width")]
        public int Width { get; set; }
    }
}
