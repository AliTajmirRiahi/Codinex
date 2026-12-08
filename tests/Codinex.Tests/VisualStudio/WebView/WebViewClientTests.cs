using System.Threading;
using System.Threading.Tasks;
using Codinex.Core.Interfaces.Services;
using Codinex.VisualStudio.WebView;
using FluentAssertions;
using Microsoft.Web.WebView2.Wpf;
using NSubstitute;
using NUnit.Framework;

namespace Codinex.Tests.VisualStudio.WebView;

[TestFixture]
public sealed class WebViewClientTests
{
    [Test]
    public async Task PostMessageAsync_ShouldComplete_WhenClientHasNoWebViewAsync()
    {
        var serializer = Substitute.For<IJsonSerializer>();
        var client = new WebViewClient(serializer);

        var act = async () => await client.PostMessageAsync(new object());

        await act.Should().NotThrowAsync();
        serializer.DidNotReceiveWithAnyArgs().Serialize(default);
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public async Task PostMessageAsync_ShouldComplete_WhenCoreWebViewIsNotInitializedAsync()
    {
        var serializer = Substitute.For<IJsonSerializer>();
        serializer.Serialize(Arg.Any<object>()).Returns("{}");
        var client = new WebViewClient(serializer);
        var webView = new WebView2();

        client.Initialize(webView);

        var act = async () => await client.PostMessageAsync(new object());

        await act.Should().NotThrowAsync();
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public async Task PostMessageAsync_ShouldCompleteWithoutSerializing_WhenWebViewWasDetachedAsync()
    {
        var serializer = Substitute.For<IJsonSerializer>();
        var client = new WebViewClient(serializer);
        var webView = new WebView2();
        client.Initialize(webView);
        client.Detach(webView);

        await client.PostMessageAsync(new object());

        serializer.DidNotReceiveWithAnyArgs().Serialize(default);
    }
}
