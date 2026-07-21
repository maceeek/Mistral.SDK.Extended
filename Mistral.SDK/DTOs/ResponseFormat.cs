using Mistral.SDK.Converters;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mistral.SDK.DTOs
{
	public class ResponseFormat
	{
		[JsonConverter(typeof(JsonPropertyNameEnumConverter<ResponseFormatEnum>))]
		public enum ResponseFormatEnum
		{
			/// <summary>
			/// Enum json for value: json_object
			/// </summary>
			[JsonPropertyName("json_object")]
			JSON = 1,

			/// <summary>
			/// Enum json_schema for value: json_schema
			/// </summary>
			[JsonPropertyName("json_schema")]
			JSON_SCHEMA = 2
		}

		/// <summary>
		/// The output type
		/// </summary>
		[JsonPropertyName("type")]
		public ResponseFormatEnum Type { get; set; }

		/// <summary>
		/// The JSON Schema response configuration when <see cref="Type"/> is <see cref="ResponseFormatEnum.JSON_SCHEMA"/>.
		/// </summary>
		[JsonPropertyName("json_schema")]
		public ResponseFormatJsonSchema JsonSchema { get; set; }
	}

	/// <summary>
	/// Describes the JSON Schema that a structured response must follow.
	/// </summary>
	public class ResponseFormatJsonSchema
	{
		/// <summary>
		/// Gets or sets the schema name.
		/// </summary>
		[JsonPropertyName("name")]
		public string Name { get; set; }

		/// <summary>
		/// Gets or sets an optional schema description.
		/// </summary>
		[JsonPropertyName("description")]
		[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		public string Description { get; set; }

		/// <summary>
		/// Gets or sets whether the model must strictly follow the schema.
		/// </summary>
		[JsonPropertyName("strict")]
		public bool Strict { get; set; }

		/// <summary>
		/// Gets or sets the JSON Schema definition.
		/// </summary>
		[JsonPropertyName("schema")]
		public JsonElement Schema { get; set; }
	}
}
