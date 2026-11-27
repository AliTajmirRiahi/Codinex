using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Codinex.VisualStudio.CommitMessages
{
    internal readonly struct GitCommitInjectionPoint
    {
        public GitCommitInjectionPoint(FrameworkElement commitTextBox, Panel hostPanel, FrameworkElement anchor, bool isIconRow, bool isOverlay = false)
        {
            CommitTextBox = commitTextBox;
            HostPanel = hostPanel;
            Anchor = anchor;
            IsIconRow = isIconRow;
            IsOverlay = isOverlay;
        }

        /// <summary>
        /// True when the control floats over the bottom-right corner of the commit box (inside
        /// the box's own Grid) because the native icon strip is hidden. Rendered as a compact
        /// icon like <see cref="IsIconRow"/>.
        /// </summary>
        public bool IsOverlay { get; }

        public FrameworkElement CommitTextBox { get; }

        public Panel HostPanel { get; }

        public FrameworkElement Anchor { get; }

        /// <summary>
        /// True when <see cref="HostPanel"/> is the native icon strip next to the commit box
        /// (holds Copilot's wand button and the "insert work item" '#' button) — the control
        /// should render as a compact icon in this case, not a full-width row.
        /// </summary>
        public bool IsIconRow { get; }
    }

    /// <summary>
    /// Locates the Git Changes commit-message textbox in Visual Studio's native window, and the
    /// best place to inject a sibling control next to it.
    /// </summary>
    internal static class GitCommitVisualTreeLocator
    {
        // Confirmed via static BAML decompilation of Microsoft.TeamFoundation.Git.Provider.dll
        // (VS 2022 17.14 and VS 2026 18.3): the commit box is LabeledTextBox "commentTextBox"
        // with NameAndAutomationId="Commit comment". Older/alternate ids kept as a fallback net.
        private static readonly string[] TextBoxCandidateIds =
        {
            "Commit comment",
            "commentTextBox",
            "textCommitMessage",
            "CommitMessageTextBox"
        };

        // The icon strip that hosts Copilot's own "Generate commit message" wand button and the
        // "Insert item" '#' button — GitPendingChangesPageView.xaml, StackPanel Grid.Column="1"
        // inside "WorkItemActions". Located by the AutomationProperties.Name/x:Name Microsoft
        // assigned those buttons, since the strip itself carries no Name/AutomationId.
        private static readonly string[] IconRowAnchorNames =
        {
            "InsertItem",
            "describeChangesButton"
        };

        private static readonly string[] IconRowAnchorAutomationNames =
        {
            "Insert item",
            "Generate commit message"
        };

        public static GitCommitInjectionPoint? Find(Window mainWindow)
        {
            if (mainWindow == null) return null;

            var textBox = FindTextBox(mainWindow);
            if (textBox == null) return null;

            var iconRowAnchor = FindIconRowAnchor(textBox);
            if (iconRowAnchor != null && VisualTreeHelper.GetParent(iconRowAnchor) is Panel iconRowPanel)
            {
                // The icon strip can exist in the visual tree yet be collapsed/zero-sized (e.g.
                // GitHub Copilot isn't loaded, so Visual Studio hides the whole strip). Injecting
                // there would leave the button invisible, so overlay the box's corner instead.
                // TEMPORARY test switch: create %TEMP%\Codinex-force-overlay.flag to behave as if
                // the native icon strip were hidden (reproduces the no-Copilot layout locally).
                var forceOverlay = System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Codinex-force-overlay.flag"));

                // While the switch is on, also collapse the native strip so '#' doesn't sit
                // under the overlay; give it back as soon as the switch is removed.
                if (forceOverlay && iconRowPanel.Visibility == Visibility.Visible)
                {
                    _forceCollapsedStrip = iconRowPanel;
                    iconRowPanel.Visibility = Visibility.Collapsed;
                }
                else if (!forceOverlay && _forceCollapsedStrip != null)
                {
                    _forceCollapsedStrip.Visibility = Visibility.Visible;
                    _forceCollapsedStrip = null;
                }

                if (IsLaidOut(iconRowPanel) && !forceOverlay)
                {
                    return new GitCommitInjectionPoint(textBox, iconRowPanel, iconRowAnchor, isIconRow: true);
                }
            }

            // No usable icon strip: place the button over the bottom-right corner of the comment
            // box — exactly where the native icons would be. The box's own Grid hosts it.
            if (VisualTreeHelper.GetParent(textBox) is Grid commentGrid)
            {
                return new GitCommitInjectionPoint(textBox, commentGrid, textBox, isIconRow: true, isOverlay: true);
            }

            // Fallback: no icon strip found (Copilot wand and '#' button both absent, or
            // ShowMessageActionButtons is off) — insert a full row above the textbox.
            var fallback = FindRowAbove(textBox);

            return fallback == null
                ? (GitCommitInjectionPoint?)null
                : new GitCommitInjectionPoint(textBox, fallback.Value.Panel, fallback.Value.Anchor, isIconRow: false);
        }

        // TEMPORARY (with the force-overlay switch): the native strip we collapsed for testing.
        private static Panel _forceCollapsedStrip;

        private static bool IsLaidOut(FrameworkElement element) =>
            element.IsVisible && element.ActualWidth > 0 && element.ActualHeight > 0;

        private static FrameworkElement FindTextBox(DependencyObject root)
        {
            foreach (var id in TextBoxCandidateIds)
            {
                if (FindByAutomationId(root, id) is FrameworkElement fe) return fe;
            }

            return null;
        }

        private static FrameworkElement FindIconRowAnchor(FrameworkElement textBox)
        {
            // Search only the Git Changes page that owns the commit box (the page view sits 8
            // levels above the textbox), not the whole window: another page/tool can contain a
            // same-named button that has nothing to do with this commit box.
            DependencyObject root = textBox;
            for (var i = 0; i < 8; i++)
            {
                var parent = VisualTreeHelper.GetParent(root);
                if (parent == null) break;
                root = parent;
            }

            foreach (var name in IconRowAnchorNames)
            {
                if (FindByName(root, name) is FrameworkElement fe) return fe;
            }

            foreach (var name in IconRowAnchorAutomationNames)
            {
                if (FindByAutomationName(root, name) is FrameworkElement fe) return fe;
            }

            return null;
        }

        private static (Panel Panel, FrameworkElement Anchor)? FindRowAbove(FrameworkElement textBox)
        {
            DependencyObject current = textBox;

            // Last resort when no ancestor has >=3 children: the nearest panel above the
            // textbox. Better a slightly mis-placed button than none at all.
            (Panel Panel, FrameworkElement Anchor)? nearest = null;

            while (true)
            {
                var up = VisualTreeHelper.GetParent(current);
                if (up == null) return nearest;

                // Skip template internals of the textbox itself and small wrapper panels
                // (section-content grids with <=2 children) until we reach the true layout
                // container that also hosts other sibling controls (>=3 children).
                if (up is TextBox || up is RichTextBox
                    || up.GetType().Name.IndexOf("TextBox", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    current = up;
                    continue;
                }

                if (up is Panel panel)
                {
                    if (panel.Children.Count >= 3)
                    {
                        return (panel, current as FrameworkElement ?? textBox);
                    }

                    if (nearest == null && !(panel is System.Windows.Controls.Primitives.TabPanel))
                    {
                        nearest = (panel, current as FrameworkElement ?? textBox);
                    }

                    current = up;
                    continue;
                }

                current = up;
            }
        }

        // The native split-button commit controls in the Git Changes window — labeled "Commit
        // All" (no staged changes) or "Commit Staged" (some changes staged). Matched by their
        // visible text/automation name rather than a fixed AutomationId, since (unlike the
        // commit textbox) no stable id has been confirmed for them.
        private static readonly string[] CommitActionButtonNames = { "Commit All", "Commit Staged" };

        /// <summary>
        /// Finds the native "Commit All"/"Commit Staged" buttons so their enabled state can be
        /// driven while a Codinex-generated commit message is pending approval.
        /// </summary>
        public static IReadOnlyList<Control> FindCommitActionButtons(Window mainWindow)
        {
            var results = new List<Control>();

            if (mainWindow == null) return results;

            CollectCommitActionButtons(mainWindow, results);

            return results;
        }

        private static void CollectCommitActionButtons(DependencyObject root, List<Control> results)
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(root);

            while (stack.Count > 0)
            {
                var current = stack.Pop();

                if (current is Control control && IsCommitActionButton(control))
                {
                    results.Add(control);
                }

                var count = VisualTreeHelper.GetChildrenCount(current);
                for (var i = 0; i < count; i++)
                {
                    stack.Push(VisualTreeHelper.GetChild(current, i));
                }
            }
        }

        internal static bool IsCommitActionButton(Control control)
        {
            // Never touch our own injected control.
            if ((control as FrameworkElement)?.Tag as string == "Codinex_GitCommit_Injected") return false;

            if (MatchesCommitActionName(AutomationProperties.GetName(control))) return true;

            return MatchesCommitActionName(ExtractText(control));
        }

        private static bool MatchesCommitActionName(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;

            var trimmed = text.Trim().Replace("_", string.Empty);

            foreach (var name in CommitActionButtonNames)
            {
                if (trimmed.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        private static string ExtractText(DependencyObject element)
        {
            switch (element)
            {
                case TextBlock textBlock:
                    return textBlock.Text;
                case AccessText accessText:
                    return accessText.Text;
                case HeaderedContentControl { Header: string header }:
                    return header;
                case HeaderedItemsControl { Header: string header }:
                    return header;
                case ContentControl { Content: string text }:
                    return text;
                case ContentControl { Content: TextBlock innerTextBlock }:
                    return innerTextBlock.Text;
                case ContentControl { Content: AccessText innerAccessText }:
                    return innerAccessText.Text;
            }

            var count = VisualTreeHelper.GetChildrenCount(element);
            for (var i = 0; i < count; i++)
            {
                var text = ExtractText(VisualTreeHelper.GetChild(element, i));
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }

            return null;
        }

        private static DependencyObject FindByAutomationId(DependencyObject root, string id)
        {
            return FindWhere(root, fe => fe.Name == id || AutomationProperties.GetAutomationId(fe) == id);
        }

        private static DependencyObject FindByName(DependencyObject root, string name)
        {
            return FindWhere(root, fe => fe.Name == name);
        }

        private static DependencyObject FindByAutomationName(DependencyObject root, string automationName)
        {
            return FindWhere(root, fe => AutomationProperties.GetName(fe) == automationName);
        }

        private static DependencyObject FindWhere(DependencyObject root, Func<FrameworkElement, bool> predicate)
        {
            if (root == null) return null;

            var stack = new Stack<DependencyObject>();
            stack.Push(root);

            while (stack.Count > 0)
            {
                var current = stack.Pop();

                if (current is FrameworkElement fe && predicate(fe))
                {
                    return current;
                }

                var count = VisualTreeHelper.GetChildrenCount(current);
                for (var i = count - 1; i >= 0; i--)
                {
                    stack.Push(VisualTreeHelper.GetChild(current, i));
                }
            }

            return null;
        }
    }
}
