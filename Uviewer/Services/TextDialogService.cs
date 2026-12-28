using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.UI;
using Uviewer.Dialogs;
using Uviewer.Models;

namespace Uviewer.Services
{
    public class TextDialogService
    {
        private readonly FrameworkElement _rootElement;
        // The viewer replaces its entry list when it opens a new document. A weak key
        // lets old thumbnails go with that list without retaining the dialog or loader.
        private readonly ConditionalWeakTable<List<ImageEntry>, Dictionary<int, ImageSource>> _pageThumbnails = new();
        internal Func<int>? GetPageThumbnailSize { get; set; }
        internal Action<int>? SetPageThumbnailSize { get; set; }
        internal Func<bool>? GetShowPageThumbnails { get; set; }
        internal Action<bool>? SetShowPageThumbnails { get; set; }

        public TextDialogService(FrameworkElement rootElement)
        {
            _rootElement = rootElement;
        }

        private XamlRoot XamlRoot => _rootElement.XamlRoot;
        private ElementTheme RequestedTheme => _rootElement.ActualTheme;

        public async Task<(Color bg, Color fg)?> ShowColorPickerAsync(Color currentBg, Color currentFg)
        {
            var dialog = new ColorPickerDialog(currentBg, currentFg)
            {
                XamlRoot = this.XamlRoot,
                RequestedTheme = this.RequestedTheme
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                return (dialog.SelectedBackgroundColor, dialog.SelectedForegroundColor);
            }
            return null;
        }

        public async Task<(int wrapLength, TextAlignment alignment, bool twoColumns)?> ShowTextOptionsAsync(int wrapLength, TextAlignment alignment, bool twoColumns)
        {
            var slider = new Slider { Minimum = 10, Maximum = 120, StepFrequency = 1, Value = wrapLength };
            var headerLabel = new TextBlock { Text = $"{Strings.TextWrapLength}: {wrapLength}" };
            slider.Header = headerLabel;
            slider.ValueChanged += (_, e) => headerLabel.Text = $"{Strings.TextWrapLength}: {(int)e.NewValue}";
            var alignmentPicker = new ComboBox
            {
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Top,
                ItemsSource = new[] { Strings.TextAlignLeft, Strings.TextAlignCenter, Strings.TextAlignRight },
                SelectedIndex = alignment == TextAlignment.Center ? 1 : alignment == TextAlignment.Right ? 2 : 0
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(alignmentPicker, Strings.TextAlignmentLabel);
            var alignmentPanel = new StackPanel { Spacing = 8 };
            alignmentPanel.Children.Add(new TextBlock { Text = Strings.TextAlignmentLabel });
            alignmentPanel.Children.Add(alignmentPicker);
            var panel = new StackPanel { Spacing = 12, Width = 360 };
            panel.Children.Add(new TextBlock { Text = Strings.TextOptionsHint, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 });
            panel.Children.Add(slider);
            panel.Children.Add(alignmentPanel);
            var twoColumnCheckBox = new CheckBox
            {
                Content = Strings.TextHorizontalTwoColumns,
                IsChecked = twoColumns
            };
            ToolTipService.SetToolTip(twoColumnCheckBox, Strings.TextHorizontalTwoColumnsHint);
            panel.Children.Add(twoColumnCheckBox);
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = RequestedTheme,
                Title = Strings.TextOptions,
                Content = panel,
                PrimaryButtonText = Strings.TextOptionsApply,
                CloseButtonText = Strings.Cancel,
                DefaultButton = ContentDialogButton.Primary
            };
            // Keep the measured content size stable while the ComboBox moves its
            // selected item into and out of the popup. The content is not laid out
            // yet when the dialog opens, so ActualHeight is still 0 in the Opened
            // event; using it directly would collapse the panel and leave the dialog
            // empty. Capture the first height reported after layout instead.
            void CaptureContentHeight(object? sender, SizeChangedEventArgs e)
            {
                if (e.NewSize.Height <= 0) return;
                panel.SizeChanged -= CaptureContentHeight;
                panel.Height = e.NewSize.Height;
            }

            panel.SizeChanged += CaptureContentHeight;
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return null;
            return ((int)slider.Value, alignmentPicker.SelectedIndex switch
            {
                1 => TextAlignment.Center,
                2 => TextAlignment.Right,
                _ => TextAlignment.Left
            }, twoColumnCheckBox.IsChecked == true);
        }

        public async Task<string?> ShowFontPickerAsync(string currentFont, string title)
        {
            var dialog = new FontPickerDialog(currentFont, title)
            {
                XamlRoot = this.XamlRoot,
                RequestedTheme = this.RequestedTheme
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                return dialog.SelectedFont;
            }
            return null;
        }

        public async Task ShowEpubNavigationAsync(
            EpubNavigationPosition position,
            int chapterCount,
            Func<int, int, Task<EpubNavigationPosition>> navigateAsync)
        {
            var dialog = new EpubNavigationDialog(position, chapterCount, navigateAsync)
            {
                XamlRoot = this.XamlRoot,
                RequestedTheme = this.RequestedTheme
            };
            await dialog.ShowAsync();
            await dialog.PendingNavigation;
        }

        public async Task<int?> ShowGoToLineAsync(int currentLine, int totalLines, string title, Func<int, Task> navigateAsync,
            Func<int, CancellationToken, Task<ImageSource?>>? thumbnailAsync = null, int thumbnailCapacity = 128,
            List<ImageEntry>? entries = null)
        {
            var completed = thumbnailAsync != null && entries != null ? _pageThumbnails.GetOrCreateValue(entries) : null;
            var dialog = new GoToLineDialog(currentLine, totalLines, title, thumbnailAsync, thumbnailCapacity, completed)
            {
                XamlRoot = this.XamlRoot,
                RequestedTheme = this.RequestedTheme
            };

            if (thumbnailAsync != null)
            {
                dialog.ThumbnailSize = GetPageThumbnailSize?.Invoke() ?? 84;
                dialog.ThumbnailsVisible = GetShowPageThumbnails?.Invoke() == true;
                dialog.ThumbnailsToggled += show => SetShowPageThumbnails?.Invoke(show);
            }

            // Serialize releases so a slower render cannot replace a later selection.
            Task navigationTask = Task.CompletedTask;
            async Task NavigateAfterAsync(Task previousNavigation, int line)
            {
                await previousNavigation;
                await navigateAsync(line);
            }

            dialog.PositionSelected += (_, line) =>
            {
                navigationTask = NavigateAfterAsync(navigationTask, line);
            };

            var result = await dialog.ShowAsync();
            // Commit once on dismissal, including Close and Escape, instead of writing on every slider tick.
            if (thumbnailAsync != null && dialog.ThumbnailSize != GetPageThumbnailSize?.Invoke())
                SetPageThumbnailSize?.Invoke(dialog.ThumbnailSize);
            await navigationTask;
            if (result == ContentDialogResult.Primary)
            {
                if (int.TryParse(dialog.EnteredText, out int line))
                {
                    return line;
                }
            }
            return null;
        }
    }
}
