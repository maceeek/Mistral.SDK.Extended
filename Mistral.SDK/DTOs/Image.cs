using System.Text.Json.Serialization;

namespace Mistral.SDK.DTOs
{
    /// <summary>
    /// Describes an image extracted from an OCR page.
    /// </summary>
    public class Image
    {
        /// <summary>
        /// Gets or sets the image identifier.
        /// </summary>
        [JsonPropertyName("id")]
        public string Id { get; set; }

        /// <summary>
        /// Gets or sets the left coordinate of the image bounding box.
        /// </summary>
        [JsonPropertyName("top_left_x")]
        public int TopLeftX { get; set; }

        /// <summary>
        /// Gets or sets the top coordinate of the image bounding box.
        /// </summary>
        [JsonPropertyName("top_left_y")]
        public int TopLeftY { get; set; }

        /// <summary>
        /// Gets or sets the right coordinate of the image bounding box.
        /// </summary>
        [JsonPropertyName("bottom_right_x")]
        public int BottomRightX { get; set; }

        /// <summary>
        /// Gets or sets the bottom coordinate of the image bounding box.
        /// </summary>
        [JsonPropertyName("bottom_right_y")]
        public int BottomRightY { get; set; }

        /// <summary>
        /// Gets or sets the extracted image as a base64 data URI.
        /// </summary>
        [JsonPropertyName("image_base64")]
        public string ImageBase64 { get; set; }
    }
}
