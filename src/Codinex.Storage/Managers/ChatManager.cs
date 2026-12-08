using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.Linq;
using System.Threading.Tasks;
using Codinex.Core.DependencyInjection.Attributes;
using Codinex.Core.DependencyInjection.Models;
using Codinex.Core.Interfaces.Workspace;
using Codinex.Core.Models.Chat;
using Codinex.Storage.Interfaces;
using Codinex.Storage.Models;
using Codinex.Storage.Services;

namespace Codinex.Storage.Managers
{
    /// <summary>
    /// Manages chat sessions persistence and lifecycle.
    /// </summary>
    [AutoDiRegister(Modules.Storage, RegistrationOrder.Foundation)]
    public class ChatManager(IStorageService storage, IFileSystem fileSystem, IWorkspaceContext workspaceContext, IConversationGroupManager conversationGroupManager)
    {
        public string CurrentGroupId => conversationGroupManager.CurrentGroup.GetId();

        /// <summary>
        /// Creates a new chat session
        /// </summary>
        public Task<ChatSessionDocument> CreateChatAsync(string providerId, string modelId)
        {
            return CreateChatAsync(providerId, modelId, CurrentGroupId);
        }

        public async Task<ChatSessionDocument> CreateChatAsync(string providerId, string modelId, string groupId)
        {
            var id = Guid.NewGuid().ToString();

            var doc = new ChatSessionDocument
            {
                Id = id,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                IsSelected = true
            };

            await DeselectAllChatsAsync(groupId);

            await SaveChatAsync(doc, groupId);

            return doc;
        }

        /// <summary>
        /// Returns the file path for a chat session
        /// </summary>
        private string GetChatPath(string chatId, string groupId)
        {
            return StoragePaths.GetChatPath(workspaceContext.SolutionName, groupId, "chat-" + chatId);
        }

        /// <summary>
        /// Loads a chat session from disk
        /// </summary>
        public Task<ChatSessionDocument> LoadChatAsync(string chatId)
        {
            return LoadChatAsync(chatId, CurrentGroupId);
        }

        public async Task<ChatSessionDocument> LoadChatAsync(string chatId, string groupId)
        {
            var path = GetChatPath(chatId, groupId);

            if (!fileSystem.File.Exists(path))
                return null;

            return await storage.LoadAsync<ChatSessionDocument>(path);
        }

        /// <summary>
        /// Saves a chat session
        /// </summary>
        public Task SaveChatAsync(ChatSessionDocument chat)
        {
            return SaveChatAsync(chat, CurrentGroupId);
        }

        public async Task SaveChatAsync(ChatSessionDocument chat, string groupId)
        {
            chat.UpdatedAt = DateTime.UtcNow;

            var path = GetChatPath(chat.Id, groupId);

            await storage.SaveAsync(path, chat);
        }

        /// <summary>
        /// Updates a chat session title
        /// </summary>
        public async Task<ChatSessionDocument> UpdateChatTitleAsync(string chatId, string title)
        {
            var chat = await LoadChatAsync(chatId);

            if (chat == null)
                return null;

            chat.Title = title;

            await SaveChatAsync(chat);

            return chat;
        }

        /// <summary>
        /// Deletes a chat session
        /// </summary>
        public void DeleteChat(string chatId)
        {
            DeleteChat(chatId, CurrentGroupId);
        }

        public void DeleteChat(string chatId, string groupId)
        {
            var path = GetChatPath(chatId, groupId);

            if (fileSystem.File.Exists(path))
                fileSystem.File.Delete(path);

            var promptsPath = StoragePaths.GetChatPromptsPath(chatId);

            if (fileSystem.Directory.Exists(promptsPath))
                fileSystem.Directory.Delete(promptsPath, true);
        }

        /// <summary>
        /// Returns all chats ordered by update date
        /// </summary>
        public Task<List<ChatSessionDocument>> GetAllChatsAsync()
        {
            return GetAllChatsAsync(CurrentGroupId);
        }

        public async Task<List<ChatSessionDocument>> GetAllChatsAsync(string groupId)
        {
            var groupPath = StoragePaths.GetGroupPath(workspaceContext.SolutionName, groupId);

            if (!fileSystem.Directory.Exists(groupPath))
                return [];

            var files = fileSystem.Directory.GetFiles(groupPath, "chat-*.json");

            var chats = new List<ChatSessionDocument>();

            foreach (var file in files)
            {
                var chat = await storage.LoadAsync<ChatSessionDocument>(file);

                if (chat != null)
                    chats.Add(chat);
            }

            return chats
                .OrderByDescending(x => x.CreatedAt)
                .ToList();
        }

        /// <summary>
        /// Selects the active chat session and deselects all other chats in the current project.
        /// </summary>
        public Task SelectChatAsync(string chatId)
        {
            return SelectChatAsync(chatId, CurrentGroupId);
        }

        public async Task SelectChatAsync(string chatId, string groupId)
        {
            if (string.IsNullOrWhiteSpace(chatId))
                throw new ArgumentException("Chat id is required.", nameof(chatId));

            var chats = await GetAllChatsAsync(groupId);
            var selectedChat = chats.FirstOrDefault(chat =>
                string.Equals(chat.Id, chatId, StringComparison.OrdinalIgnoreCase));

            if (selectedChat == null)
                throw new InvalidOperationException($"Chat session '{chatId}' was not found.");

            foreach (var chat in chats)
            {
                var shouldBeSelected = string.Equals(chat.Id, chatId, StringComparison.OrdinalIgnoreCase);

                if (chat.IsSelected == shouldBeSelected)
                    continue;

                chat.IsSelected = shouldBeSelected;
                await SaveChatAsync(chat, groupId);
            }
        }

        private async Task DeselectAllChatsAsync(string groupId)
        {
            var chats = await GetAllChatsAsync(groupId);

            foreach (var chat in chats.Where(chat => chat.IsSelected))
            {
                chat.IsSelected = false;
                await SaveChatAsync(chat, groupId);
            }
        }

        /// <summary>
        /// Returns the last N messages for AI context
        /// </summary>
        public async Task<List<ChatMessage>> GetRecentMessages(string chatId, int count)
        {
            var chat = await LoadChatAsync(chatId);

            if (chat == null)
                return [];

            return chat.Messages
                .Take(count)
                .ToList();
        }
    }
}
