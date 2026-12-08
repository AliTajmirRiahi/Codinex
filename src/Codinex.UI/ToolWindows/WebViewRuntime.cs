using System;
using System.IO;
using System.Threading.Tasks;
using Codinex.VisualStudio.Interfaces;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Codinex.UI.ToolWindows
{
    internal static class WebViewRuntime
    {
        internal static Task<bool> TryInitializeAsync(WebView2 webView, IVsOutputLogger logger)
        {
            return TryInitializeAsync(async () =>
            {
                var userDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CodinexExtension");
                var environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
                await webView.EnsureCoreWebView2Async(environment);
            }, logger);
        }

        internal static async Task<bool> TryInitializeAsync(Func<Task> initialize, IVsOutputLogger logger)
        {
            try
            {
                await initialize();
                return true;
            }
            catch (WebView2RuntimeNotFoundException exception)
            {
                logger.WriteLine($"[WebView2] A compatible WebView2 Runtime could not be found.{Environment.NewLine}{exception}");
                return false;
            }
        }
    }
}
