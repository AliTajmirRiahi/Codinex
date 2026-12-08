using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace Codinex.UI.ToolWindows
{
    internal partial class WebViewRuntimeUnavailableControl : UserControl
    {
        public WebViewRuntimeUnavailableControl()
        {
            InitializeComponent();
        }

        private void OnDownloadRequested(object sender, RequestNavigateEventArgs e)
        {
            e.Handled = true;

            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                DownloadAddress.Text = e.Uri.AbsoluteUri;
                DownloadAddress.Visibility = Visibility.Visible;
                DownloadAddress.Focus();
                DownloadAddress.SelectAll();
            }
        }
    }
}
