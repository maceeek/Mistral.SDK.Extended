using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mistral.SDK.DTOs;

namespace Mistral.SDK.Converters
{
    public class ChatMessageJsonConverter : JsonConverter<ChatMessage>
    {
        public override ChatMessage Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;
            var message = new ChatMessage();

            if (root.TryGetProperty("role", out JsonElement role))
            {
                message.Role = JsonSerializer.Deserialize<ChatMessage.RoleEnum>(role.GetRawText(), options);
            }

            if (root.TryGetProperty("name", out JsonElement name) && name.ValueKind != JsonValueKind.Null)
            {
                message.Name = name.GetString();
            }

            if (root.TryGetProperty("tool_call_id", out JsonElement toolCallId) && toolCallId.ValueKind != JsonValueKind.Null)
            {
                message.ToolCallId = toolCallId.GetString();
            }

            if (root.TryGetProperty("tool_calls", out JsonElement toolCalls) && toolCalls.ValueKind != JsonValueKind.Null)
            {
                message.ToolCalls = JsonSerializer.Deserialize<List<ToolCall>>(toolCalls.GetRawText(), options);
            }

            if (root.TryGetProperty("content", out JsonElement content))
            {
                switch (content.ValueKind)
                {
                    case JsonValueKind.Array:
                        string rawContent = content.GetRawText();
                        message.Content = rawContent;
                        message.ContentChunks = JsonSerializer.Deserialize<List<ChatMessageContentChunk>>(rawContent, options);
                        break;

                    case JsonValueKind.String:
                        message.Content = content.GetString();
                        break;

                    case JsonValueKind.Null:
                        message.Content = null;
                        break;

                    default:
                        throw new JsonException(
                            $"Unexpected JSON value kind '{content.ValueKind}' for chat message content. Expected a string, array, or null.");
                }
            }

            return message;
        }

        public override void Write(Utf8JsonWriter writer, ChatMessage value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();

            writer.WritePropertyName("role");
            JsonSerializer.Serialize(writer, value.Role, options);

            if (value.Name is not null)
            {
                writer.WriteString("name", value.Name);
            }

            writer.WritePropertyName("content");
            if (value.ContentChunks is not null)
            {
                JsonSerializer.Serialize(writer, value.ContentChunks, options);
            }
            else
            {
                if (value.Content is null)
                {
                    writer.WriteNullValue();
                }
                else
                {
                    writer.WriteStringValue(value.Content);
                }
            }

            if (value.ToolCalls is not null)
            {
                writer.WritePropertyName("tool_calls");
                JsonSerializer.Serialize(writer, value.ToolCalls, options);
            }

            if (value.ToolCallId is not null)
            {
                writer.WriteString("tool_call_id", value.ToolCallId);
            }

            writer.WriteEndObject();
        }
    }
}
