using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.Extensions.AI;
using Mistral.SDK.DTOs;
using System.Text.Json.Serialization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mistral.SDK.Completions
{
    public partial class CompletionsEndpoint : IChatClient
    {
        private static readonly Regex s_validFunctionCallIdRegex = new("^[a-zA-Z0-9]{9}$");

        async Task<ChatResponse> IChatClient.GetResponseAsync(
            IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages, ChatOptions options, CancellationToken cancellationToken)
        {
            if (Client.UseOcrEndpoint)
            {
                return await GetOcrResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
            }

            var response = await GetCompletionAsync(CreateRequest(messages, options), cancellationToken).ConfigureAwait(false);

            Microsoft.Extensions.AI.ChatMessage message = new(ChatRole.Assistant, ProcessResponseContent(response))
            {
                MessageId = response.Id ?? Guid.NewGuid().ToString("N"),
            };

            var completion = new ChatResponse(message)
            {
                ModelId = response.Model,
                ResponseId = response.Id,
                RawRepresentation = response,
                FinishReason = ToChatFinishReason(response.Choices.FirstOrDefault()?.FinishReason),
            };

            if (response.Usage is { } usage)
            {
                completion.Usage = new UsageDetails()
                {
                    InputTokenCount = usage.PromptTokens,
                    OutputTokenCount = usage.CompletionTokens,
                    TotalTokenCount = usage.TotalTokens
                };
            }

            return completion;
        }

        async IAsyncEnumerable<ChatResponseUpdate> IChatClient.GetStreamingResponseAsync(
            IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages, ChatOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (Client.UseOcrEndpoint)
            {
                ChatResponse response = await GetOcrResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
                Microsoft.Extensions.AI.ChatMessage message = response.Messages[0];

                yield return new ChatResponseUpdate(message.Role, response.Text)
                {
                    MessageId = message.MessageId,
                    ModelId = response.ModelId,
                    RawRepresentation = response.RawRepresentation,
                    ResponseId = response.ResponseId,
                    FinishReason = response.FinishReason,
                };
                yield break;
            }

            await foreach (var response in StreamCompletionAsync(CreateRequest(messages, options), cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                foreach (var choice in response.Choices)
                {
                    var role = choice.Delta?.Role switch
                    {
                        DTOs.ChatMessage.RoleEnum.System => ChatRole.System,
                        DTOs.ChatMessage.RoleEnum.User => ChatRole.User,
                        DTOs.ChatMessage.RoleEnum.Assistant => ChatRole.Assistant,
                        DTOs.ChatMessage.RoleEnum.Tool => ChatRole.Tool,
                        _ => ChatRole.Assistant,
                    };

                    var update = new ChatResponseUpdate(role, CreateDeltaContents(choice.Delta))
                    {
                        MessageId = response.Id,
                        ModelId = response.Model,
                        RawRepresentation = response,
                        ResponseId = response.Id,
                        FinishReason = ToChatFinishReason(choice.FinishReason),
                    };

                    if (choice.Delta?.ToolCalls is { Count: > 0 })
                    {
                        foreach (var toolCall in choice.Delta.ToolCalls)
                        {
                            Dictionary<string, object> arguments = null;
                            if (toolCall.Function.Arguments is not null)
                            {
                                arguments = JsonSerializer.Deserialize<Dictionary<string, object>>(toolCall.Function.Arguments.ToString());
                            }

                            update.Contents.Add(new FunctionCallContent(
                                toolCall.Id,
                                toolCall.Function.Name,
                                arguments));
                        }
                    }

                    yield return update;
                }

                if (response.Usage is { } usage)
                {
                    yield return new ChatResponseUpdate()
                    {
                        Contents = new List<AIContent>()
                        {
                            new UsageContent(new UsageDetails()
                            {
                                InputTokenCount = usage.PromptTokens,
                                OutputTokenCount = usage.CompletionTokens,
                                TotalTokenCount = usage.TotalTokens
                            })
                        },
                        MessageId = response.Id,
                        ModelId = response.Model,
                        ResponseId = response.Id,
                    };
                }
            }
        }

        private async Task<ChatResponse> GetOcrResponseAsync(
            IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages,
            ChatOptions options,
            CancellationToken cancellationToken)
        {
            OCRRequest request = CreateOcrRequest(messages, options);
            OCRResponse response = await Client.OCR.GetOCRAsync(request, cancellationToken).ConfigureAwait(false);
            string markdown = string.Join(
                Environment.NewLine + Environment.NewLine,
                response.Pages?
                    .Select(page => page.Markdown)
                    .Where(content => !string.IsNullOrEmpty(content)) ?? []);
            string messageId = Guid.NewGuid().ToString("N");
            Microsoft.Extensions.AI.ChatMessage message = new(ChatRole.Assistant, markdown)
            {
                MessageId = messageId,
            };

            return new ChatResponse(message)
            {
                ModelId = response.Model ?? request.Model,
                RawRepresentation = response,
                FinishReason = ChatFinishReason.Stop,
            };
        }

        private OCRRequest CreateOcrRequest(
            IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages,
            ChatOptions options)
        {
            ArgumentNullException.ThrowIfNull(messages);

            OCRRequest request = options?.RawRepresentationFactory?.Invoke(this) as OCRRequest ?? new OCRRequest();
            request.Model ??= options?.ModelId ?? ModelDefinitions.MistralOCR;

            if (request.Document is not null)
            {
                return request;
            }

            DTOs.Document document = null;
            foreach (AIContent content in messages.SelectMany(message => message.Contents))
            {
                DTOs.Document candidate = content switch
                {
                    Microsoft.Extensions.AI.DataContent data => CreateOcrDocument(
                        data.HasTopLevelMediaType("image"),
                        data.Uri),
                    Microsoft.Extensions.AI.UriContent uri => CreateOcrDocument(
                        uri.HasTopLevelMediaType("image"),
                        uri.Uri.ToString()),
                    _ => null,
                };

                if (candidate is null)
                {
                    continue;
                }

                if (document is not null)
                {
                    throw new ArgumentException(
                        "OCR mode supports exactly one DataContent or UriContent input per request.",
                        nameof(messages));
                }

                document = candidate;
            }

            request.Document = document ?? throw new ArgumentException(
                "OCR mode requires one DataContent or UriContent input.",
                nameof(messages));
            return request;

            static DTOs.Document CreateOcrDocument(bool isImage, string uri) => new()
            {
                Type = isImage ? "image_url" : "document_url",
                ImageUrl = isImage ? uri : null,
                DocumentUrl = isImage ? null : uri,
            };
        }

        private ChatCompletionRequest CreateRequest(IEnumerable<Microsoft.Extensions.AI.ChatMessage> chatMessages, ChatOptions options)
        {
            ChatCompletionRequest request = options?.RawRepresentationFactory?.Invoke(this) as ChatCompletionRequest ?? new();

            request.Messages ??= [];

            if (options?.Instructions is { } instructions)
            {
                request.Messages.Add(new DTOs.ChatMessage(DTOs.ChatMessage.RoleEnum.System, instructions));
            }

            request.Messages.AddRange(chatMessages.SelectMany(m =>
            {
                return ToChatMessageDTO(m);
                static IEnumerable<DTOs.ChatMessage> ToChatMessageDTO(Microsoft.Extensions.AI.ChatMessage m)
                {
                    DTOs.ChatMessage.RoleEnum role =
                        m.Role == ChatRole.System ? DTOs.ChatMessage.RoleEnum.System :
                        m.Role == ChatRole.Assistant ? DTOs.ChatMessage.RoleEnum.Assistant :
                        m.Role == ChatRole.Tool ? DTOs.ChatMessage.RoleEnum.Tool :
                        DTOs.ChatMessage.RoleEnum.User;

                    List<DTOs.ChatMessageContentChunk> chunks = null;

                    foreach (AIContent content in m.Contents)
                    {
                        switch (content)
                        {
                            case Microsoft.Extensions.AI.TextContent tc:
                                (chunks ??= []).Add(new DTOs.ChatMessageContentChunk
                                {
                                    Type = "text",
                                    Text = tc.Text,
                                });
                                break;

                            case Microsoft.Extensions.AI.DataContent dc:
                                bool isImage = dc.HasTopLevelMediaType("image");
                                (chunks ??= []).Add(new DTOs.ChatMessageContentChunk
                                {
                                    Type = isImage ? "image_url" : "document_url",
                                    ImageUrl = isImage ? dc.Uri : null,
                                    DocumentUrl = isImage ? null : dc.Uri,
                                });
                                break;

                            case Microsoft.Extensions.AI.FunctionCallContent fcc:
                                yield return new DTOs.ChatMessage()
                                {
                                    Role = DTOs.ChatMessage.RoleEnum.Assistant,
                                    ToolCalls = new List<ToolCall>()
                                    {
                                        new ToolCall()
                                        {
                                            Id = fcc.CallId,
                                            Function = new ToolCallParameter()
                                            {
                                                Arguments = JsonSerializer.SerializeToNode(fcc.Arguments),
                                                Name = fcc.Name,
                                            }
                                        }
                                    }
                                };
                                break;

                            case Microsoft.Extensions.AI.FunctionResultContent frc:
                                yield return new DTOs.ChatMessage(frc.CallId, frc.CallId, frc.Result?.ToString());
                                break;
                        }
                    }

                    if (chunks is { Count: > 0 })
                    {
                        if (chunks.Count == 1 && chunks[0].Type == "text")
                        {
                            yield return new DTOs.ChatMessage(role, chunks[0].Text);
                        }
                        else
                        {
                            yield return new DTOs.ChatMessage
                            {
                                Role = role,
                                Content = string.Empty,
                                ContentChunks = chunks,
                            };
                        }
                    }
                }
            }));

            // Mistral has a bunch of requirements about the structure of messages. Try to avoid the most common issues.
            {
                const string EmptyMessage = "\u200b";

                // There needs to be at least one user or assistant message.
                if (request.Messages.Count == 0 ||
                    request.Messages.All(m => m.Role is not (DTOs.ChatMessage.RoleEnum.User or DTOs.ChatMessage.RoleEnum.Assistant)))
                {
                    request.Messages.Add(new DTOs.ChatMessage(DTOs.ChatMessage.RoleEnum.User, EmptyMessage));
                }

                // System messages should be at the beginning and consolidated into one message.
                string systemMessage = string.Join("\n", request.Messages.Where(m => m.Role == DTOs.ChatMessage.RoleEnum.System).Select(m => m.Content));
                if (!string.IsNullOrWhiteSpace(systemMessage))
                {
                    request.Messages.RemoveAll(m => m.Role == DTOs.ChatMessage.RoleEnum.System);
                    request.Messages.Insert(0, new(DTOs.ChatMessage.RoleEnum.System, systemMessage));
                }

                // Function call IDs must be in a very specific format, nine [a-zA-Z0-9] characters.
                // If any aren't, remove them.
                for (int i = 0; i < request.Messages.Count; i++)
                {
                    var m = request.Messages[i];
                    if (m.ToolCallId is not null && !s_validFunctionCallIdRegex.IsMatch(m.ToolCallId))
                    {
                        request.Messages[i] = null;
                    }
                    else if (m.ToolCalls is { Count: > 0 })
                    {
                        m.ToolCalls.RemoveAll(static tc => !s_validFunctionCallIdRegex.IsMatch(tc.Id));
                        if (m.ToolCalls.Count == 0)
                        {
                            request.Messages[i] = null;
                        }
                    }
                }
                request.Messages.RemoveAll(static m => m is null);

                // User messages should be consolidated so that two user messages don't appear in a row.
                for (int i = 0; i < request.Messages.Count - 1; i++)
                {
                    if (request.Messages[i].Role != DTOs.ChatMessage.RoleEnum.User)
                    {
                        continue;
                    }

                    int next = i + 1;
                    while (next < request.Messages.Count && request.Messages[next].Role == DTOs.ChatMessage.RoleEnum.User) next++;

                    if (i + 1 < next)
                    {
                        DTOs.ChatMessage consolidated = request.Messages[i];
                        foreach (DTOs.ChatMessage message in request.Messages.Skip(i + 1).Take(next - (i + 1)))
                        {
                            MergeUserMessages(consolidated, message);
                        }

                        request.Messages.RemoveRange(i + 1, next - (i + 1));
                    }
                }

                static void MergeUserMessages(DTOs.ChatMessage into, DTOs.ChatMessage other)
                {
                    if (into.ContentChunks is null && other.ContentChunks is null)
                    {
                        into.Content = string.Join("\n", into.Content, other.Content);
                        return;
                    }

                    into.ContentChunks ??= [];
                    if (!string.IsNullOrEmpty(into.Content))
                    {
                        into.ContentChunks.Insert(0, new DTOs.ChatMessageContentChunk
                        {
                            Type = "text",
                            Text = into.Content,
                        });
                    }

                    if (other.ContentChunks is { Count: > 0 })
                    {
                        into.ContentChunks.AddRange(other.ContentChunks);
                    }
                    else if (!string.IsNullOrEmpty(other.Content))
                    {
                        into.ContentChunks.Add(new DTOs.ChatMessageContentChunk
                        {
                            Type = "text",
                            Text = other.Content,
                        });
                    }

                    into.Content = string.Empty;
                }

                // Tool messages must be followed by an assistant message if there's anything next.
                for (int i = 0; i < request.Messages.Count; i++)
                {
                    if (request.Messages[i].Role == DTOs.ChatMessage.RoleEnum.Tool &&
                        i + 1 < request.Messages.Count &&
                        request.Messages[i + 1].Role != DTOs.ChatMessage.RoleEnum.Assistant)
                    {
                        request.Messages.Insert(i + 1, new DTOs.ChatMessage(DTOs.ChatMessage.RoleEnum.Assistant, EmptyMessage));
                    }
                }

                // The last message must not be Assistant.
                if (request.Messages[request.Messages.Count - 1].Role == DTOs.ChatMessage.RoleEnum.Assistant)
                {
                    request.Messages.Add(new DTOs.ChatMessage(DTOs.ChatMessage.RoleEnum.User, EmptyMessage));
                }
            }

            request.Model ??= options?.ModelId;
            request.Temperature ??= (decimal?)options?.Temperature;
            request.TopP ??= (decimal?)options?.TopP;
            request.MaxTokens ??= options?.MaxOutputTokens;
            request.ParallelToolCalls = options?.AllowMultipleToolCalls ?? request.ParallelToolCalls;
            request.RandomSeed ??= (int?)options?.Seed;

            if (options?.ResponseFormat is ChatResponseFormatJson chatResponseFormatJson)
            {
                request.ResponseFormat ??= chatResponseFormatJson.Schema is JsonElement schema
                    ? new ResponseFormat
                    {
                        Type = ResponseFormat.ResponseFormatEnum.JSON_SCHEMA,
                        JsonSchema = new ResponseFormatJsonSchema
                        {
                            Schema = schema,
                            Name = chatResponseFormatJson.SchemaName,
                            Description = chatResponseFormatJson.SchemaDescription,
                            Strict = true,
                        },
                    }
                    : new ResponseFormat { Type = ResponseFormat.ResponseFormatEnum.JSON };
            }

            List<Common.Tool> tools = null;
            if (options?.Tools is not null)
            {
                tools = options
                    .Tools
                    .OfType<AIFunctionDeclaration>()
                    .Select(f => new Common.Tool(new Common.Function(
                        f.Name,
                        f.Description,
                        JsonSerializer.SerializeToNode(JsonSerializer.Deserialize<FunctionParameters>(f.JsonSchema)))))
                    .ToList();
            }

            if (tools is { Count: > 0 })
            {
                if (request.Tools is null)
                {
                    request.Tools = tools;
                }
                else
                {
                    tools.AddRange(request.Tools);
                    request.Tools = tools;
                }

                if (options.ToolMode is RequiredChatToolMode r)
                {
                    request.ToolChoice = ToolChoiceType.Any;
                }
                else if (options.ToolMode is AutoChatToolMode or null)
                {
                    request.ToolChoice = ToolChoiceType.Auto;
                }
                else if (options.ToolMode is NoneChatToolMode)
                {
                    request.ToolChoice = ToolChoiceType.none;
                }
            }

            return request;
        }

        private static List<AIContent> ProcessResponseContent(ChatCompletionResponse response)
        {
            List<AIContent> contents = new();

            foreach (var content in response.Choices)
            {
                if (content.Message.ContentChunks is not null)
                {
                    contents.AddRange(CreateChunkContents(content.Message.ContentChunks));
                }
                else
                {
                    contents.Add(new Microsoft.Extensions.AI.TextContent(content.Message.Content));
                }

                if (content.Message.ToolCalls is not null)
                {
                    foreach (var toolCall in content.Message.ToolCalls)
                    {
                        Dictionary<string, object> arguments = null;
                        if (toolCall.Function.Arguments is not null)
                        {
                            arguments = JsonSerializer.Deserialize<Dictionary<string, object>>(toolCall.Function.Arguments.ToString());
                        }

                        contents.Add(new FunctionCallContent(
                            toolCall.Id,
                            toolCall.Function.Name,
                            arguments));
                    }
                }
            }

            return contents;
        }

        private static List<AIContent> CreateDeltaContents(DTOs.ChatMessage delta)
        {
            if (delta?.ContentChunks is not null)
            {
                return CreateChunkContents(delta.ContentChunks);
            }

            return delta?.Content is null ? [] : [new Microsoft.Extensions.AI.TextContent(delta.Content)];
        }

        // Reasoning models return the content as an array of chunks. Thinking chunks are mapped to TextReasoningContent,
        // so the model's reasoning is not part of ChatResponse.Text; chunks without a text mapping keep their raw representation.
        private static List<AIContent> CreateChunkContents(List<DTOs.ChatMessageContentChunk> chunks)
        {
            return chunks.Select(chunk => chunk.Type switch
            {
                "thinking" => new TextReasoningContent(GetThinkingText(chunk)) { RawRepresentation = chunk },
                "text" => new Microsoft.Extensions.AI.TextContent(chunk.Text) { RawRepresentation = chunk },
                _ => new AIContent { RawRepresentation = chunk },
            }).ToList();
        }

        private static string GetThinkingText(DTOs.ChatMessageContentChunk chunk)
        {
            if (chunk.AdditionalProperties?.TryGetValue("thinking", out JsonElement thinking) is not true ||
                thinking.ValueKind != JsonValueKind.Array)
            {
                return string.Empty;
            }

            return string.Concat(thinking.EnumerateArray()
                .Where(part => part.ValueKind == JsonValueKind.Object && part.TryGetProperty("text", out _))
                .Select(part => part.GetProperty("text").GetString()));
        }

        private static ChatFinishReason? ToChatFinishReason(Choice.FinishReasonEnum? finishReason) =>
            finishReason switch
            {
                null => null,
                Choice.FinishReasonEnum.Stop => ChatFinishReason.Stop,
                Choice.FinishReasonEnum.Length => ChatFinishReason.Length,
                Choice.FinishReasonEnum.ModelLength => ChatFinishReason.Length,
                Choice.FinishReasonEnum.ToolCalls => ChatFinishReason.ToolCalls,
                _ => null,
            };

        void IDisposable.Dispose() { }

        object IChatClient.GetService(Type serviceType, object serviceKey) =>
            serviceKey is not null ? null :
            serviceType == typeof(ChatClientMetadata) ? GetChatClientMetadata() :
            serviceType?.IsInstanceOfType(this) is true ? this : 
            null;

        private ChatClientMetadata GetChatClientMetadata() =>
            Client.UseOcrEndpoint
                ? _ocrMetadata ??= new ChatClientMetadata(
                    nameof(MistralClient),
                    new Uri(string.Format(Client.ApiUrlFormat, Client.ApiVersion, "ocr")),
                    ModelDefinitions.MistralOCR)
                : _metadata ??= new ChatClientMetadata(nameof(MistralClient), new Uri(Url));

        private ChatClientMetadata _metadata;
        private ChatClientMetadata _ocrMetadata;

        private sealed class FunctionParameters
        {
            [JsonPropertyName("type")]
            public string Type { get; set; } = "object";

            [JsonPropertyName("required")]
            public List<string> Required { get; set; } = [];

            [JsonPropertyName("properties")]
            public Dictionary<string, JsonElement> Properties { get; set; } = [];
        }
    }

    
}
