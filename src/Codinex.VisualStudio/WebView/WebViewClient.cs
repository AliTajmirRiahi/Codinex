using Microsoft.Web.WebView2.Wpf;
using System;
using System.Threading.Tasks;
using Codinex.Core.DependencyInjection.Attributes;
using Codinex.Core.DependencyInjection.Models;
using Codinex.Core.Interfaces.Services;
using Codinex.VisualStudio.Interfaces;

#pragma warning disable VSTHRD001 // vs-threading analyzer suppressed project-wide for the VS-integration layer; call sites are audited manually.

namespace Codinex.VisualStudio.WebView;

/// <summary>
/// WebView2-backed implementation of IWebViewClient.
/// </summary>
[AutoDiRegister(Modules.VisualStudio, RegistrationOrder.Infrastructure)]
public sealed class WebViewClient(IJsonSerializer serializer) : IWebViewClient
{
    private volatile WebView2 _webView;

    // Add this method to connect the UI element later
    public void Initialize(WebView2 webView)
    {
        _webView = webView;
    }

    public void Detach(WebView2 webView)
    {
        if (ReferenceEquals(_webView, webView))
            _webView = null;
    }

    public Task PostMessageAsync(object message)
    {
        var webView = _webView;
        if (webView == null)
            return Task.CompletedTask;

        var dispatcher = webView.Dispatcher;
        if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            return Task.CompletedTask;

        var json = serializer.Serialize(message);

        try
        {
            dispatcher.Invoke(() =>
            {
                if (!ReferenceEquals(_webView, webView))
                    return;

                var coreWebView = webView.CoreWebView2;
                if (coreWebView == null)
                    return;

                coreWebView.PostWebMessageAsJson(json);
            });
        }
        catch (ObjectDisposedException)
        {
            // The tool window can close while a response is in flight.
        }
        catch (InvalidOperationException) when (
            dispatcher.HasShutdownStarted ||
            dispatcher.HasShutdownFinished ||
            !ReferenceEquals(_webView, webView))
        {
            // WebView2 or its dispatcher may already be shutting down.
        }

        return Task.CompletedTask;
    }
}
