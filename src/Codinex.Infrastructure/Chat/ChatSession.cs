using Codinex.Storage;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Codinex.Core.Chat;
using Codinex.Core.Interfaces.Chat;
using Codinex.Core.Models.Chat;
using Codinex.Storage.Commons;
using Codinex.Storage.Managers;
using Codinex.Storage.Models;

namespace Codinex.Infrastructure.Chat
{
    /// <summary>
    /// Represents a persisted chat session scoped to the conversation group where it was loaded or created.
    /// 
    /// This class is responsible for:
    /// - Holding chat messages
    /// - Managing message history
    /// - Providing a memory window (e.g., last 10 messages)
    /// 
    /// The group scope is kept on the session so asynchronous chat responses continue to save
    /// to the correct conversation group even if the user switches groups while waiting.
    /// </summary>
    public sealed class ChatSession(ChatManager chatManager, string groupId) : IChatSession
    {
        private List<ChatMessage> _messages = new();

        public string GroupId { get; } = groupId;

        public string SessionId { get; private set; } = Guid.NewGuid().ToString();

        public IReadOnlyList<ChatMessage> Messages => _messages.AsReadOnly();

        /// <summary>
        /// Loads a session by ID.
        /// </summary>
        public async Task LoadAsync(string sessionId)
        {
            SessionId = sessionId ?? throw new ArgumentNullException(nameof(sessionId));

            var chatData = await ChatSessionDocumentAsync(sessionId, GroupId);

            _messages = chatData?.Messages ?? new List<ChatMessage>();
        }

        /// <summary>
        /// Saves the current session state.
        /// </summary>
        public async Task<bool> SaveAsync()
        {
            var chatData = await ChatSessionDocumentAsync(SessionId, GroupId);

            var isTitleChanged = false;

            if (_messages.Count > 0 && chatData.Title == Statics.NewChatTitle)
            {
                chatData.Title = ChatTitleGenerator.Generate(_messages.First().Content);
                isTitleChanged = true;
            }

            chatData.Messages = _messages
                .Select(CreatePersistableMessage)
                .ToList();

            await chatManager.SaveChatAsync(chatData, GroupId);

            return isTitleChanged;
        }

        private static ChatMessage CreatePersistableMessage(ChatMessage message)
        {
            return new ChatMessage
            {
                Role = message.Role,
                Content = message.Content,
                Data = message.Data,
                ToolCalls = message.ToolCalls,
                ToolCallId = message.ToolCallId,
                Context = CreatePersistableContext(message.Context),
                ProviderId = message.ProviderId,
                ProviderName = message.ProviderName,
                ModelId = message.ModelId,
                ModelName = message.ModelName,
                IsPreprocessorAnswer = message.IsPreprocessorAnswer,
                ChatMessageId = message.ChatMessageId,
                CreatedAt = message.CreatedAt,
            };
        }

        private static ChatMessageRequestContext CreatePersistableContext(ChatMessageRequestContext context)
        {
            if (context == null)
                return null;

            return new ChatMessageRequestContext
            {
                SelectedCommand = context.SelectedCommand,
                SelectedAgent = context.SelectedAgent,
                SelectedReferences = context.SelectedReferences
            };
        }

        /// <summary>
        /// Adds a user message to the session.
        /// </summary>
        public ChatMessage AddUserMessage(string content, ChatMessageRequestContext context)
        {
            if (string.IsNullOrWhiteSpace(content))
                throw new Exception("");

            var msg = new ChatMessage
            {
                Role = "user",
                Content = content,
                Context = context,
                CreatedAt = DateTime.UtcNow,
            };

            _messages.Add(msg);

            return msg;
        }

        /// <summary>
        /// Adds an assistant message to the session.
        /// </summary>
        public ChatMessage AddAssistantMessage(
            string content,
            string providerId,
            string modelId,
            string providerName,
            string modelName,
            bool isPreprocessorAnswer = false,
            string chatMessageId = null)
        {
            if (string.IsNullOrWhiteSpace(content))
                throw new Exception("Ai message respones is null");

            var msg = new ChatMessage
            {
                Role = "assistant",
                Content = content,
                ProviderId = providerId,
                ProviderName = providerName,
                ModelId = modelId,
                ModelName = modelName,
                IsPreprocessorAnswer = isPreprocessorAnswer,
                ChatMessageId = chatMessageId,
                CreatedAt = DateTime.UtcNow,
            };

            _messages.Add(msg);

            return msg;
        }

        /// <summary>
        /// Returns the last N messages ordered chronologically.
        /// </summary>
        public IReadOnlyList<ChatMessage> GetRecentMessages(int count)
        {
            if (count <= 0)
                return new List<ChatMessage>();

            // OrderBy+Take alone would return the OLDEST N messages; the most recent N must be
            // selected first, then re-sorted back into chronological order for the caller.
            return _messages
                .OrderByDescending(m => m.CreatedAt)
                .Take(count)
                .OrderBy(m => m.CreatedAt)
                .Select(CreateHistoryMessage)
                .ToList();
        }

        private static ChatMessage CreateHistoryMessage(ChatMessage message)
        {
            return new ChatMessage
            {
                Role = message.Role,
                Content = message.Content,
                Data = message.Data,
                ToolCalls = message.ToolCalls,
                ToolCallId = message.ToolCallId,
                Context = message.Context,
                CreatedAt = message.CreatedAt,
            };
        }

        /// <summary>
        /// Asynchronously retrieves the chat session document associated with the specified session ID.
        /// </summary>
        /// <param name="sessionId">The unique identifier of the chat session to load. Cannot be null or empty.</param>
        /// <returns>A <see cref="ChatSessionDocument"/> representing the loaded chat session. Returns null if the session does
        /// not exist.</returns>
        /// <exception cref="InvalidOperationException">Thrown if the requested chat session does not exist in its conversation group.</exception>
        private async Task<ChatSessionDocument> ChatSessionDocumentAsync(string sessionId, string groupId)
        {
            var chatData = await chatManager.LoadChatAsync(sessionId, groupId);

            return chatData ?? throw new InvalidOperationException(
                $"Chat session with ID {sessionId} was not found in conversation group {groupId}.");
        }
    }
}
