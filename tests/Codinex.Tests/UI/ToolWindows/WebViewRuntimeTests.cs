using System;
using System.Threading.Tasks;
using Codinex.UI.ToolWindows;
using Codinex.VisualStudio.Interfaces;
using FluentAssertions;
using Microsoft.Web.WebView2.Core;
using NSubstitute;
using NUnit.Framework;

namespace Codinex.Tests.UI.ToolWindows;

[TestFixture]
public sealed class WebViewRuntimeTests
{
    [Test]
    public async Task TryInitializeAsync_ShouldLogAndReturnFalse_WhenRuntimeIsMissingAsync()
    {
        var logger = Substitute.For<IVsOutputLogger>();
        var runtimeException = new WebView2RuntimeNotFoundException(
            "Couldn't find a compatible WebView2 Runtime.");

        var initialized = await WebViewRuntime.TryInitializeAsync(
            () => Task.FromException(runtimeException),
            logger);

        initialized.Should().BeFalse();
        logger.Received(1).WriteLine(Arg.Is<string>(message =>
            message.Contains("[WebView2]") &&
            message.Contains(runtimeException.Message)));
    }

    [Test]
    public async Task TryInitializeAsync_ShouldReturnTrue_WhenInitializationSucceedsAsync()
    {
        var logger = Substitute.For<IVsOutputLogger>();

        var initialized = await WebViewRuntime.TryInitializeAsync(
            () => Task.CompletedTask,
            logger);

        initialized.Should().BeTrue();
        logger.DidNotReceiveWithAnyArgs().WriteLine(default!);
    }

    [Test]
    public async Task TryInitializeAsync_ShouldPropagateOtherInitializationErrorsAsync()
    {
        var logger = Substitute.For<IVsOutputLogger>();
        var exception = new InvalidOperationException("Unexpected initialization error.");

        Func<Task> action = async () =>
        {
            await WebViewRuntime.TryInitializeAsync(
                () => Task.FromException(exception),
                logger);
        };

        await action.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage(exception.Message);
        logger.DidNotReceiveWithAnyArgs().WriteLine(default!);
    }
}
