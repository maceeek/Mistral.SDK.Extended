using System;
using Microsoft.Extensions.AI;

namespace Mistral.SDK
{
    /// <summary>
    /// Provides convenience extensions for <see cref="MistralClient"/>.
    /// </summary>
    public static class MistralClientExtensions
    {
        /// <summary>
        /// Returns the chat-completions adapter exposed by the client.
        /// </summary>
        /// <param name="client">The Mistral client.</param>
        /// <returns>The client's <see cref="MistralClient.Completions"/> endpoint as an <see cref="IChatClient"/>.</returns>
        public static IChatClient AsIChatClient(this MistralClient client)
        {
            ArgumentNullException.ThrowIfNull(client);
            return client.Completions;
        }
    }
}
