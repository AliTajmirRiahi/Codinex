using Codinex.Storage;
using System;
using System.Linq;
using System.Threading.Tasks;
using Codinex.Core.DependencyInjection.Attributes;
using Codinex.Core.DependencyInjection.Models;
using Codinex.Core.Interfaces.Chat;
using Codinex.Storage.Managers;

namespace Codinex.Infrastructure.Chat
{
    [AutoDiRegister(Modules.Chat, RegistrationOrder.Infrastructure)]
    public class ChatSessionService(ChatManager chatManager, ProviderManager providerManager)
    {
        /// <summary>
        /// Gets the currently active chat session.
        /// </summary>
        /// <remarks>This property is read-only and is set internally. It returns null if no chat session
        /// is currently active.</remarks>
        public IChatSession ActiveSession { get; private set; }

        /// <summary>
        /// Initializes the chat session asynchronously by loading an existing empty chat session if available, or
        /// creating a new session if none exist.
        /// </summary>
        /// <remarks>If there are existing chat sessions, the method attempts to load the first session
        /// that does not contain any messages. If no such session exists, a new chat session is created using the
        /// currently active provider and model. If no provider and model are active, initialization completes without
        /// creating a session.</remarks>
        /// <returns>A task that represents the asynchronous initialization operation.</returns>
        public async Task InitializeAsync()
        {
            var groupId = chatManager.CurrentGroupId;
            var chats = await chatManager.GetAllChatsAsync(groupId);

            var selectedChat = chats.FirstOrDefault(c => c.IsSelected);

            if (selectedChat != null)
            {
                await LoadSessionAsync(selectedChat.Id, groupId);
                return;
            }

            var emptyChat = chats.FirstOrDefault(c => c.Messages == null || !c.Messages.Any());

            if (emptyChat != null)
            {
                await LoadSessionAsync(emptyChat.Id, groupId);
                return;
            }

            var activeProvider = providerManager.ActiveProvider;
            var activeModel = providerManager.ActiveModel;

            if (activeProvider == null || activeModel == null)
                return;

            await CreateNewSessionAsync(activeProvider.Id, activeModel.Id, groupId);
        }
        /// <summary>
        /// Asynchronously creates a new chat session using the specified provider and model identifiers.
        /// </summary>
        /// <remarks>This method creates a new chat session and loads it based on the generated document
        /// ID. Ensure that the specified provider and model identifiers correspond to valid configurations.</remarks>
        /// <param name="providerId">The unique identifier of the chat provider to use for the new session. Cannot be null or empty.</param>
        /// <param name="modelId">The unique identifier of the model to associate with the new chat session. Cannot be null or empty.</param>
        /// <returns>A task that represents the asynchronous operation.</returns>
        public async Task CreateNewSessionAsync(string providerId, string modelId)
        {
            var groupId = chatManager.CurrentGroupId;
            await CreateNewSessionAsync(providerId, modelId, groupId);
        }

        public async Task CreateNewSessionAsync(string providerId, string modelId, string groupId)
        {
            var doc = await chatManager.CreateChatAsync(providerId, modelId, groupId);

            await LoadSessionAsync(doc.Id, groupId);
        }
        /// <summary>
        /// Asynchronously loads a chat session using the specified session identifier and sets it as the active
        /// session.
        /// </summary>
        /// <remarks>After the session is loaded, it becomes the active session for subsequent
        /// interactions.</remarks>
        /// <param name="sessionId">The unique identifier of the session to load. This value must not be null or empty.</param>
        /// <returns>A task that represents the asynchronous operation of loading the session.</returns>
        public async Task LoadSessionAsync(string sessionId)
        {
            var groupId = chatManager.CurrentGroupId;
            await LoadSessionAsync(sessionId, groupId);
        }

        public async Task LoadSessionAsync(string sessionId, string groupId)
        {
            var chats = await chatManager.GetAllChatsAsync(groupId);
            var requestedChat = chats.FirstOrDefault(chat =>
                string.Equals(chat.Id, sessionId, StringComparison.OrdinalIgnoreCase));

            if (requestedChat == null)
            {
                // The WebView can hold a stale chat ID after a group or chat list update.
                // Keep the selection in the current group and restore its selected chat.
                requestedChat = chats.FirstOrDefault(chat => chat.IsSelected)
                    ?? chats.FirstOrDefault();

                if (requestedChat == null)
                {
                    var activeProvider = providerManager.ActiveProvider;
                    var activeModel = providerManager.ActiveModel;

                    if (activeProvider == null || activeModel == null)
                        return;

                    var newChat = await chatManager.CreateChatAsync(
                        activeProvider.Id,
                        activeModel.Id,
                        groupId);
                    sessionId = newChat.Id;
                }
                else
                {
                    sessionId = requestedChat.Id;
                }
            }

            await chatManager.SelectChatAsync(sessionId, groupId);

            var session = new ChatSession(chatManager, groupId);

            await session.LoadAsync(sessionId);

            ActiveSession = session;
        }
    }
}
