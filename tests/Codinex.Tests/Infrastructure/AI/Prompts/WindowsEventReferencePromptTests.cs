using System;
using System.Linq;
using System.Text;
using Codinex.Core.Chat;
using Codinex.Core.Models.Chat;
using Codinex.Core.Models.References;
using Codinex.Core.Workspace.Prompt;
using NUnit.Framework;

namespace Codinex.Tests.Infrastructure.AI.Prompts;

public sealed class WindowsEventReferencePromptTests
{
    [Test]
    public void Build_IncludesSelectedLogSummariesWithinTheSharedBudget()
    {
        var references = Enumerable.Range(1, 6).Select(index => new ReferenceItem
        {
            Id = $"windows-event:Application:{index}",
            Name = $"Event #{index}",
            Type = ReferenceKind.Log,
            Metadata = new ReferenceMetadata
            {
                Content = $"Event #{index}\r\n" + string.Concat(Enumerable.Repeat("خطای برنامه 🙂 ", 50))
            }
        }).Append(new ReferenceItem { Type = ReferenceKind.File, Name = "app.cs" }).ToArray();

        var builder = new ChatMessageBuilder(new ReferenceContextFormatter(), new PromptProfiler(), new ToolHistoryCompactor());
        var result = builder.Build(new ChatMessageBuildRequest
        {
            DraftText = "Explain these failures",
            ConversationHistory = Array.Empty<ChatMessage>(),
            SelectedReferences = references
        }, new PromptContext());

        var content = result.Messages.Last().Content;
        var logLines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.StartsWith("[Log] ", StringComparison.Ordinal))
            .ToArray();

        Assert.That(logLines, Has.Length.EqualTo(4));
        Assert.That(logLines.Sum(line => Encoding.UTF8.GetByteCount(line)), Is.LessThanOrEqualTo(560));
        Assert.That(logLines.All(line => line.EndsWith("...", StringComparison.Ordinal) && !line.Contains("\ufffd")), Is.True);
        Assert.That(content, Does.Not.Contain("Event #5").And.Contain("app.cs"));
    }
}
