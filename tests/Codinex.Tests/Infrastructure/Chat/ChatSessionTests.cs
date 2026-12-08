using System;
using System.Threading.Tasks;
using System.IO.Abstractions;
using Codinex.Core.Interfaces.Workspace;
using Codinex.Core.Models.Chat;
using Codinex.Infrastructure.Chat;
using Codinex.Storage.Interfaces;
using Codinex.Storage.Managers;
using Codinex.Storage.Models;
using Codinex.Storage.Services;
using FluentAssertions;
using NSubstitute;
using NUnit.Framework;

namespace Codinex.Tests.Infrastructure.Chat;

[TestFixture]
public sealed class ChatSessionTests
{
    [Test]
    public async Task SaveAsync_ShouldUseOriginalConversationGroup_WhenCurrentGroupChangesAsync()
    {
        const string solutionName = "ChatSessionTests";
        const string sessionId = "session-id";
        var originalGroup = new ConversationGroup { Id = Guid.NewGuid() };
        var currentGroup = originalGroup;
        var conversationGroupManager = Substitute.For<IConversationGroupManager>();
        conversationGroupManager.CurrentGroup.Returns(_ => currentGroup);

        var workspaceContext = Substitute.For<IWorkspaceContext>();
        workspaceContext.SolutionName.Returns(solutionName);

        var file = Substitute.For<IFile>();
        file.Exists(Arg.Any<string>()).Returns(true);
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Returns(file);

        var document = new ChatSessionDocument { Id = sessionId, Title = "Existing chat" };
        var storage = Substitute.For<IStorageService>();
        var originalPath = StoragePaths.GetChatPath(
            solutionName,
            originalGroup.GetId(),
            "chat-" + sessionId);
        storage.LoadAsync<ChatSessionDocument>(originalPath).Returns(Task.FromResult(document));

        var chatManager = new ChatManager(storage, fileSystem, workspaceContext, conversationGroupManager);
        var session = new ChatSession(chatManager, originalGroup.GetId());
        await session.LoadAsync(sessionId);
        session.AddUserMessage("Hello", null);

        currentGroup = new ConversationGroup { Id = Guid.NewGuid() };

        await session.SaveAsync();

        await storage.Received(1).SaveAsync(
            originalPath,
            Arg.Is<ChatSessionDocument>(saved => saved.Id == sessionId));
        session.GroupId.Should().Be(originalGroup.GetId());
    }
}
