using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Codinex.Core.Conversation;
using Codinex.Core.Interfaces.AI;
using Codinex.Core.Interfaces.Chat;
using Codinex.Core.Interfaces.Services;
using Codinex.Core.Models.AI;
using Codinex.Core.Models.Chat;
using Codinex.Core.Models.Tools;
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
public sealed class GeminiCompatibleProviderTests
{
    [Test]
    public async Task SendStreamAsync_ShouldPreserveThoughtSignatureAcrossToolCallHistoryAsync()
    {
        var providerManager = new ProviderManager(
            Substitute.For<IStorageService>(),
            new JsonSerializationService(),
            Substitute.For<IProviderModelService>(),
            Substitute.For<IProviderCapabilityChecker>());
        var provider = new AiProvider("gemini", "Gemini", "gemini", "https://example.test");
        provider.Enable();
        provider.AddModel(new AiModel("gemini-test", "Gemini Test", 4096, true, true));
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

        var response = """{"candidates":[{"content":{"parts":[{"functionCall":{"name":"list_directory","args":{"path":"."}},"thoughtSignature":"opaque-signature"}]}}]}""";
        object outgoingPayload = null;
        client.StreamPostAsync(
                Arg.Any<AiProvider>(),
                Arg.Any<string>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                outgoingPayload = call.ArgAt<object>(2);
                return StreamResponseAsync(response);
            });

        var sut = new GeminiCompatibleProvider(
            new JsonSerializationService(),
            providerManager,
            Substitute.For<IAiToolRegistry>(),
            client,
            promptProfiler,
            promptRecorder);

        ConversationEvent toolRequested = null;
        await foreach (var item in sut.SendStreamAsync(Array.Empty<ChatMessage>()))
        {
            if (item.Type == ConversationEventType.ToolRequested)
                toolRequested = item;
        }

        var toolPayload = toolRequested.Payload.ToObject<ToolRequestedPayload>();
        var assistantMessage = toolPayload.AssistantMessage;
        assistantMessage.ToolCalls[0].ThoughtSignature.Should().Be("opaque-signature");

        response = """{"candidates":[{"content":{"parts":[{"text":"done"}]}}]}""";
        await foreach (var _ in sut.SendStreamAsync(new[] { assistantMessage }))
        {
        }

        var request = (JObject)outgoingPayload;
        request["contents"]?[0]?["parts"]?[0]?["thoughtSignature"]?.Value<string>()
            .Should().Be("opaque-signature");
    }

    private static async IAsyncEnumerable<string> StreamResponseAsync(
        string response,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();
        yield return response;
    }
}
