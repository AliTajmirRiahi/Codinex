using System;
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

    private static ChatSessionService CreateService(ProviderManager providerManager)
    {
        var conversationGroupManager = Substitute.For<IConversationGroupManager>();
        conversationGroupManager.CurrentGroup.Returns(new ConversationGroup { Id = Guid.NewGuid() });

        var workspaceContext = Substitute.For<IWorkspaceContext>();
        workspaceContext.SolutionName.Returns("CodinexTest_" + Guid.NewGuid().ToString("N"));

        var chatManager = new ChatManager(
            Substitute.For<IStorageService>(),
            new FileSystem(),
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
