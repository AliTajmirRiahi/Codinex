using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Codinex.Core.Interfaces.AI;
using Codinex.Core.Interfaces.Workspace;
using Codinex.Core.Models.AI;
using Codinex.Infrastructure.Chat;
using Codinex.Infrastructure.Serialization;
using Codinex.Storage.Interfaces;
using Codinex.Storage.Managers;
using Codinex.Storage.Models;
using FluentAssertions;
using NSubstitute;
using NUnit.Framework;
using System.IO.Abstractions;

namespace Codinex.Tests.Infrastructure.Chat;

[TestFixture]
public sealed class ChatSessionServiceTests
{
    [Test]
    public async System.Threading.Tasks.Task InitializeAsync_ShouldLeaveSessionUninitialized_WhenActiveProviderHasNoCurrentModelAsync()
    {
        var providerManager = CreateProviderManager();
        var provider = new AiProvider("provider", "Provider", "openai", "https://example.test");
        provider.Enable();
        provider.AddModel(new AiModel("model", "Model", 1000, true, false));
        providerManager.Providers.Add(provider);

        var service = CreateService(providerManager);

        await service.InitializeAsync();

        service.ActiveSession.Should().BeNull();
    }

    [Test]
    public async System.Threading.Tasks.Task InitializeAsync_ShouldLeaveSessionUninitialized_WhenNoProviderIsActiveAsync()
    {
        var service = CreateService(CreateProviderManager());

        await service.InitializeAsync();

        service.ActiveSession.Should().BeNull();
    }

    [Test]
    public async System.Threading.Tasks.Task LoadSessionAsync_ShouldRestoreCurrentGroupChat_WhenRequestedChatNoLongerExistsAsync()
    {
        var providerManager = CreateProviderManager();
        var service = CreateService(providerManager, out var chatManager);
        var removedChat = await chatManager.CreateChatAsync("provider", "model");
        var remainingChat = await chatManager.CreateChatAsync("provider", "model");
        await service.LoadSessionAsync(removedChat.Id);

        chatManager.DeleteChat(removedChat.Id);

        await service.LoadSessionAsync(removedChat.Id);

        service.ActiveSession.SessionId.Should().Be(remainingChat.Id);
    }

    private static ChatSessionService CreateService(ProviderManager providerManager)
    {
        return CreateService(providerManager, out _);
    }

    private static ChatSessionService CreateService(
        ProviderManager providerManager,
        out ChatManager chatManager)
    {
        var conversationGroupManager = Substitute.For<IConversationGroupManager>();
        conversationGroupManager.CurrentGroup.Returns(new ConversationGroup { Id = Guid.NewGuid() });

        var workspaceContext = Substitute.For<IWorkspaceContext>();
        workspaceContext.SolutionName.Returns("CodinexTest_" + Guid.NewGuid().ToString("N"));

        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.Path.Returns(new FileSystem().Path);
        var directory = Substitute.For<IDirectory>();
        var file = Substitute.For<IFile>();
        var documents = new Dictionary<string, ChatSessionDocument>(StringComparer.OrdinalIgnoreCase);
        directory.Exists(Arg.Any<string>()).Returns(true);
        directory.GetFiles(Arg.Any<string>(), Arg.Any<string>()).Returns(_ => documents.Keys.ToArray());
        file.Exists(Arg.Any<string>()).Returns(call => documents.ContainsKey(call.Arg<string>()));
        file.When(x => x.Delete(Arg.Any<string>()))
            .Do(call => documents.Remove(call.Arg<string>()));
        fileSystem.Directory.Returns(directory);
        fileSystem.File.Returns(file);

        var storage = Substitute.For<IStorageService>();
        storage.LoadAsync<ChatSessionDocument>(Arg.Any<string>())
            .Returns(call => Task.FromResult(documents.TryGetValue(call.Arg<string>(), out var document)
                ? document
                : null));
        storage.SaveAsync(Arg.Any<string>(), Arg.Any<ChatSessionDocument>())
            .Returns(call =>
            {
                documents[call.ArgAt<string>(0)] = call.ArgAt<ChatSessionDocument>(1);
                return Task.CompletedTask;
            });

        chatManager = new ChatManager(
            storage,
            fileSystem,
            workspaceContext,
            conversationGroupManager);

        return new ChatSessionService(chatManager, providerManager);
    }

    private static ProviderManager CreateProviderManager()
    {
        return new ProviderManager(
            Substitute.For<IStorageService>(),
            new JsonSerializationService(),
            Substitute.For<IProviderModelService>(),
            Substitute.For<IProviderCapabilityChecker>());
    }
}
