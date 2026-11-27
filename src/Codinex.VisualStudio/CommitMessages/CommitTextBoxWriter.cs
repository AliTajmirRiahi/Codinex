using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Interop;

#pragma warning disable VSTHRD110, VSTHRD001 // vs-threading analyzers suppressed project-wide for the VS-integration layer; call sites are audited manually.

namespace Codinex.VisualStudio.CommitMessages
{
    /// <summary>
    /// Writes text into the native Git Changes commit textbox found by
    /// <see cref="GitCommitVisualTreeLocator"/>. Must be called on the UI thread.
    /// </summary>
    internal static class CommitTextBoxWriter
    {
        public static bool TryWrite(FrameworkElement textBox, string text)
        {
            if (textBox == null) return false;

            // Paste first: a real Ctrl+V goes through the textbox's own paste handling, which
            // correctly preserves embedded newlines for multi-line commit messages. VS's private
            // LabeledTextBox automation-peer implementation of IValueProvider.SetValue strips
            // embedded newlines (title and body collapse onto one line with no separator at
            // all), so ValuePattern is only used as a last-resort fallback below.
            if (TryWriteViaKeyboard(textBox, text))
            {
                return true;
            }

            return TrySetValuePattern(textBox, text);
        }

        public static bool TryClear(FrameworkElement textBox)
        {
            if (textBox == null) return false;

            // Clearing through UI Automation is synchronous and avoids racing the queued
            // Ctrl+A/Ctrl+V paste used for generated text. Fall back to the keyboard path only
            // when the native text box does not expose a writable value pattern.
            if (TrySetValuePattern(textBox, string.Empty))
            {
                return true;
            }

            return TryWriteViaKeyboard(textBox, string.Empty);
        }

        private static bool TrySetValuePattern(FrameworkElement textBox, string text)
        {
            try
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(textBox)
                           ?? FrameworkElementAutomationPeer.CreatePeerForElement(textBox);

                if (peer?.GetPattern(PatternInterface.Value) is IValueProvider valuePattern
                    && !valuePattern.IsReadOnly)
                {
                    valuePattern.SetValue(text ?? string.Empty);
                    return true;
                }
            }
            catch
            {
                // give up — never let a UI write crash VS
            }

            return false;
        }

        private static bool TryWriteViaKeyboard(FrameworkElement textBox, string text)
        {
            try
            {
                // A synthetic keybd_event Ctrl+A/Ctrl+V is a *global* OS-level keystroke: Windows
                // delivers it to whatever control currently holds real Win32 keyboard focus, not
                // wherever WPF's Focus()/Keyboard.Focus() below just pointed. If the user clicked
                // into another control while generation was running in the background — most
                // notably the chat input, which is hosted in a WebView2 and therefore owns its
                // own native child HWND — that control keeps real OS focus regardless of what we
                // do to the WPF focus state. Force the VS window to the foreground and confirm
                // the commit box actually became the focused element before gambling with a
                // global keystroke; otherwise bail out and let the caller fall back to the
                // value-pattern write, which targets the control directly and can't leak into an
                // unrelated input.
                if (PresentationSource.FromVisual(textBox) is HwndSource hwndSource)
                {
                    NativeMethods.SetForegroundWindow(hwndSource.Handle);
                }

                textBox.Focus();
                Keyboard.Focus(textBox);

                if (!ReferenceEquals(Keyboard.FocusedElement, textBox))
                {
                    return false;
                }

                var previousClipboard = TryGetClipboardText();

                Clipboard.SetText(text ?? string.Empty);

                NativeMethods.SendCtrlA();
                Thread.Sleep(30);
                NativeMethods.SendCtrlV();

                if (previousClipboard != null)
                {
                    // SendCtrlV() only queues the keystroke (via keybd_event) — it does not
                    // process it. We're still running synchronously on the UI thread, so the
                    // actual paste hasn't happened yet. Restoring the clipboard here races the
                    // paste and silently pastes the OLD clipboard content instead of ours.
                    // Defer the restore to ApplicationIdle so it runs only after the input
                    // queue (including our injected keys) has actually been processed.
                    textBox.Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                        new System.Action(() =>
                        {
                            try { Clipboard.SetText(previousClipboard); } catch { /* ignore */ }
                        }));
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Makes the textbox read-only for review and returns the action that restores its native
        /// state. Falls back to IsEnabled when the control does not expose IsReadOnly.
        /// </summary>
        public static Action LockForReview(FrameworkElement textBox)
        {
            try
            {
                var type = textBox.GetType();
                var dependencyProperty = DependencyPropertyDescriptor.FromName("IsReadOnly", type, type)?.DependencyProperty;
                if (dependencyProperty != null)
                {
                    return SetReviewValue(textBox, dependencyProperty, true);
                }

                var property = type.GetProperty("IsReadOnly");
                if (property != null && property.CanRead && property.CanWrite
                    && property.GetValue(textBox) is bool wasReadOnly)
                {
                    if (wasReadOnly) return null;

                    property.SetValue(textBox, true);
                    return () => property.SetValue(textBox, wasReadOnly);
                }
            }
            catch
            {
                // fall through to the IsEnabled fallback
            }

            return SetReviewValue(textBox, UIElement.IsEnabledProperty, false);
        }

        private static Action SetReviewValue(FrameworkElement textBox, DependencyProperty property, bool value)
        {
            if (Equals(textBox.GetValue(property), value)) return null;

            // Keep the Visual Studio binding and let WPF re-evaluate it when review ends.
            textBox.SetCurrentValue(property, value);
            return () => textBox.InvalidateProperty(property);
        }

        private static string TryGetClipboardText()
        {
            try
            {
                return Clipboard.ContainsText() ? Clipboard.GetText() : null;
            }
            catch
            {
                return null;
            }
        }

        private static class NativeMethods
        {
            [DllImport("user32.dll")]
            private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, System.UIntPtr dwExtraInfo);

            [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool SetForegroundWindowNative(System.IntPtr hWnd);

            public static void SetForegroundWindow(System.IntPtr hWnd) => _ = SetForegroundWindowNative(hWnd);

            private const byte VK_CONTROL = 0x11;
            private const byte VK_A = 0x41;
            private const byte VK_V = 0x56;
            private const uint KEYEVENTF_KEYUP = 0x0002;

            public static void SendCtrlA()
            {
                keybd_event(VK_CONTROL, 0, 0, System.UIntPtr.Zero);
                keybd_event(VK_A, 0, 0, System.UIntPtr.Zero);
                keybd_event(VK_A, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
            }

            public static void SendCtrlV()
            {
                keybd_event(VK_CONTROL, 0, 0, System.UIntPtr.Zero);
                keybd_event(VK_V, 0, 0, System.UIntPtr.Zero);
                keybd_event(VK_V, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
            }
        }
    }
}
