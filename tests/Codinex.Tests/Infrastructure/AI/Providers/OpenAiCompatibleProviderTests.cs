using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Codinex.Core.Conversation;
using Codinex.Core.Interfaces.AI;
using Codinex.Core.Interfaces.Chat;
using Codinex.Core.Interfaces.Services;
using Codinex.Core.Models.AI;
using Codinex.Core.Models.Chat;
using Codinex.Core.Tools;
using Codinex.Core.Workspace.Prompt;
using Codinex.Infrastructure.AI.Providers;
using Codinex.Infrastructure.Serialization;
using Codinex.Storage.Interfaces;
using Codinex.Storage.Managers;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NSubstitute;
using NUnit.Framework;

namespace Codinex.Tests.Infrastructure.AI.Providers;

[TestFixture]
public sealed class OpenAiCompatibleProviderTests
{
    [Test]
    public async Task SendStreamAsync_ShouldMoveSystemMessagesBeforeConversationMessagesAsync()
    {
        var providerManager = new ProviderManager(
            Substitute.For<IStorageService>(),
            new JsonSerializationService(),
            Substitute.For<IProviderModelService>(),
            Substitute.For<IProviderCapabilityChecker>());
        var provider = new AiProvider("test", "Test", "openai", "https://example.test");
        provider.Enable();
        provider.AddModel(new AiModel("test-model", "Test Model", 4096, true, true));
        providerManager.Providers.Add(provider);

        var client = Substitute.For<IProviderClient>();
        var promptProfiler = Substitute.For<IPromptProfiler>();
        promptProfiler.Profile(Arg.Any<PromptContext>()).Returns(new PromptProfileResult());
        var promptRecorder = Substitute.For<IPromptRecorder>();
        promptRecorder.RecordAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        var toolRegistry = Substitute.For<IAiToolRegistry>();
        toolRegistry.GetAll().Returns(Array.Empty<IAiTool>());

        object outgoingPayload = null;
        client.StreamPostAsync(
                Arg.Any<AiProvider>(),
                Arg.Any<string>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                outgoingPayload = call.ArgAt<object>(2);
                return StreamResponseAsync(
                    """{"choices":[{"delta":{"content":"ok"}}]}""",
                    "[DONE]");
            });

        var sut = new OpenAiCompatibleProvider(
            new JsonSerializationService(),
            providerManager,
            toolRegistry,
            client,
            promptProfiler,
            promptRecorder);
        ChatMessage[] messages =
        [
            new() { Role = "system", Content = "base instruction" },
            new() { Role = "user", Content = "previous question" },
            new() { Role = "system", Content = "legacy system context" },
            new() { Role = "assistant", Content = "previous answer" }
        ];

        await foreach (var _ in sut.SendStreamAsync(messages))
        {
        }

        var request = JObject.FromObject(outgoingPayload);
        var requestMessages = (JArray)request["messages"];
        requestMessages.Select(message => message["role"]?.Value<string>())
            .Should().Equal("system", "system", "user", "assistant");
        requestMessages[1]["content"]?.Value<string>().Should().Be("legacy system context");
        requestMessages[2]["content"]?.Value<string>().Should().Be("previous question");
    }

    private static async IAsyncEnumerable<string> StreamResponseAsync(
        params string[] responses)
    {
        foreach (var response in responses)
        {
            await Task.Yield();
            yield return response;
        }
    }
}
