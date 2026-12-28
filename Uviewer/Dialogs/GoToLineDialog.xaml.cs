using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Media;

namespace Uviewer.Dialogs
{
    public sealed partial class GoToLineDialog : ContentDialog
    {
        public string EnteredText => InputBox.Text;
        public string DialogTitle { get; }
        public string Placeholder { get; }
        public string CurrentLineText { get; set; }
        public string TotalLinesText { get; }
        public event EventHandler<int>? PositionSelected;

        internal event Action<bool>? ThumbnailsToggled;
        internal bool ThumbnailsVisible
        {
            get => ShowThumbnails.IsChecked == true;
            set => ShowThumbnails.IsChecked = value;
        }

        internal int ThumbnailSize
        {
            get => (int)SizeSlider.Value;
            set => SizeSlider.Value = value;
        }

        private int TileWidth => ThumbnailSize + 16;
        private double? _resizeCenter;
        private readonly Func<int, CancellationToken, Task<ImageSource?>>? _thumbnailAsync;
        private readonly SemaphoreSlim _loadSlots = new(2);
        private readonly Dictionary<int, (Button Button, Image Image, CancellationTokenSource Cancellation)> _tiles = new();

        private readonly int _totalLines;
        private bool _closed;
        private int? _lastThumbnailPage;
        private bool _isSynchronizing = true;
        private uint? _sliderPointerId;

        public GoToLineDialog(int currentLine, int totalLines, string title,
            Func<int, CancellationToken, Task<ImageSource?>>? thumbnailAsync = null)
        {
            _totalLines = Math.Max(1, totalLines);
            DialogTitle = title;
            Placeholder = $"1 - {_totalLines}";
            TotalLinesText = _totalLines.ToString();
            CurrentLineText = Math.Clamp(currentLine, 1, _totalLines).ToString();

            this.InitializeComponent();
            _thumbnailAsync = thumbnailAsync;
            if (thumbnailAsync != null)
            {
                ShowThumbnails.Visibility = Visibility.Visible;
                ApplyThumbnailSize();
                SizeSlider.ValueChanged += ThumbnailSizeChanged;
                ThumbnailCanvas.AddHandler(UIElement.PointerWheelChangedEvent,
                    new PointerEventHandler(ScrollThumbnails), true);
                XamlRoot? root = null;
                Opened += (_, _) =>
                {
                    root = XamlRoot;
                    root.Changed += OnRootChanged;
                    UpdateDialogWidth();
                };
                Closed += (_, _) =>
                {
                    if (root != null) root.Changed -= OnRootChanged;
                    _closed = true;
                    RefreshTiles();
                };
            }
            PositionSlider.Maximum = _totalLines;
            PositionSlider.Value = Math.Clamp(currentLine, 1, _totalLines);
            PositionSlider.IsEnabled = _totalLines > 1;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PositionSlider, title);
            // Slider handles pointer events internally; also receive handled events
            // so releasing its thumb commits the selected position.
            PositionSlider.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(PositionSlider_PointerPressed), true);
            PositionSlider.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(PositionSlider_PointerReleased), true);
            PositionSlider.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(PositionSlider_PointerCanceled), true);
            _isSynchronizing = false;
            InputBox.SelectAll();
        }

        private void InputBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isSynchronizing) return;

            bool isValid = int.TryParse(InputBox.Text, out int line) && line >= 1 && line <= _totalLines;
            IsPrimaryButtonEnabled = isValid;
            if (!isValid) return;

            _isSynchronizing = true;
            try
            {
                PositionSlider.Value = line;
                CenterThumbnails();
            }
            finally
            {
                _isSynchronizing = false;
            }
        }

        private void PositionSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_isSynchronizing) return;

            UpdateSelectedPosition(e.NewValue);
        }

        private void UpdateSelectedPosition(double value)
        {
            _isSynchronizing = true;
            try
            {
                CurrentLineText = ((int)Math.Round(value)).ToString();
                InputBox.Text = CurrentLineText;
                IsPrimaryButtonEnabled = true;
                CenterThumbnails();
            }
            finally
            {
                _isSynchronizing = false;
            }
        }

        private void PositionSlider_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (e.GetCurrentPoint(PositionSlider).Properties.IsLeftButtonPressed ||
                e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Touch)
            {
                _sliderPointerId ??= e.Pointer.PointerId;
            }
        }

        private void PositionSlider_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (_sliderPointerId != e.Pointer.PointerId) return;

            _sliderPointerId = null;
            UpdateSelectedPosition(PositionSlider.Value);
            PositionSelected?.Invoke(this, (int)Math.Round(PositionSlider.Value));
        }

        private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => UpdateDialogWidth();

        private void UpdateDialogWidth()
        {
            if (XamlRoot == null) return;
            // Reserve space for dialog padding and the margins around the popup.
            double available = Math.Max(0, XamlRoot.Size.Width - 96);
            DialogPanel.Width = Math.Min(ThumbnailsVisible ? 1000 : 300, available);
        }

        private void ToggleThumbnails(object sender, RoutedEventArgs e)
        {
            bool show = ThumbnailsVisible;
            UpdateDialogWidth();
            ThumbnailsToggled?.Invoke(show);
            ThumbnailSizePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            ThumbnailScroll.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show)
                DispatcherQueue.TryEnqueue(CenterThumbnails);
            else
                RefreshTiles();
        }

        private void ThumbnailSizeChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            // Keep the pages being browsed in view even if the selected page is far away.
            if (ThumbnailsVisible && ThumbnailScroll.ViewportWidth > 0)
                _resizeCenter ??= (ThumbnailScroll.HorizontalOffset + ThumbnailScroll.ViewportWidth / 2)
                    / (e.OldValue + 16);
            ApplyThumbnailSize();
        }

        private void ApplyThumbnailSize()
        {
            SizeValue.Text = ThumbnailSize.ToString();
            ThumbnailCanvas.Width = (double)TileWidth * _totalLines;
            ThumbnailCanvas.Height = ThumbnailSize + 42;
            ThumbnailScroll.Height = ThumbnailCanvas.Height + 22;
            foreach (var (page, tile) in _tiles)
                LayoutTile(page, tile.Button, tile.Image);
        }

        private void LayoutTile(int page, Button button, Image image)
        {
            image.Width = ThumbnailSize;
            image.Height = ThumbnailSize + 10;
            button.Width = TileWidth - 4;
            button.Height = ThumbnailCanvas.Height - 2;
            Canvas.SetLeft(button, (page - 1) * (double)TileWidth + 2);
        }

        private void ThumbnailScroll_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_resizeCenter is double center)
            {
                _resizeCenter = null;
                ScrollToCenter(center);
            }
            else CenterThumbnails();
        }

        private void CenterThumbnails() => ScrollToCenter(PositionSlider.Value - 0.5);

        private void ScrollToCenter(double center)
        {
            if (_closed || !ThumbnailsVisible || ThumbnailScroll.ViewportWidth <= 0) return;
            double offset = center * TileWidth - ThumbnailScroll.ViewportWidth / 2;
            ThumbnailScroll.ChangeView(Math.Clamp(offset, 0, ThumbnailScroll.ScrollableWidth), null, null, true);
            RefreshTiles();
        }

        private void ScrollThumbnails(object sender, PointerRoutedEventArgs e)
        {
            var properties = e.GetCurrentPoint(ThumbnailScroll).Properties;
            if (properties.IsHorizontalMouseWheel || e.Handled) return;
            double offset = ThumbnailScroll.HorizontalOffset - properties.MouseWheelDelta / 120.0 * TileWidth;
            ThumbnailScroll.ChangeView(Math.Clamp(offset, 0, ThumbnailScroll.ScrollableWidth), null, null, true);
            e.Handled = true;
        }

        private void ThumbnailScroll_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e) => RefreshTiles();

        private void RefreshTiles()
        {
            // Keep one extra page on either side, even for very large archives.
            double left = ThumbnailScroll.HorizontalOffset;
            int first = Math.Max(1, (int)(left / TileWidth));
            int last = !_closed && ThumbnailsVisible
                ? Math.Min(_totalLines, (int)Math.Ceiling((left + ThumbnailScroll.ViewportWidth) / TileWidth) + 1)
                : 0;
            foreach (int page in _tiles.Keys.ToArray())
            {
                if (page >= first && page <= last) continue;
                var tile = _tiles[page];
                _tiles.Remove(page);
                tile.Cancellation.Cancel();
                tile.Cancellation.Dispose();
                ThumbnailCanvas.Children.Remove(tile.Button);
            }

            for (int page = first; page <= last; page++)
            {
                if (!_tiles.TryGetValue(page, out var tile))
                {
                    var image = new Image { Stretch = Stretch.Uniform };
                    var panel = new StackPanel();
                    panel.Children.Add(image);
                    panel.Children.Add(new TextBlock { Text = page.ToString(), HorizontalAlignment = HorizontalAlignment.Center });
                    var button = new Button { Content = panel, Tag = page, Padding = new Thickness(2) };
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, page.ToString());
                    button.Click += Thumbnail_Click;
                    button.PreviewKeyDown += Thumbnail_PreviewKeyDown;
                    LayoutTile(page, button, image);
                    ThumbnailCanvas.Children.Add(button);
                    tile = (button, image, new CancellationTokenSource());
                    _tiles.Add(page, tile);
                    _ = LoadThumbnailAsync(page, image, tile.Cancellation.Token);
                }
                tile.Button.Style = (Style)Application.Current.Resources[
                    page == (int)PositionSlider.Value ? "AccentButtonStyle" : "DefaultButtonStyle"];
            }
        }

        private async Task LoadThumbnailAsync(int page, Image image, CancellationToken token)
        {
            try
            {
                await _loadSlots.WaitAsync(token);
                try
                {
                    var source = await _thumbnailAsync!(page, token);
                    if (!token.IsCancellationRequested) image.Source = source;
                }
                finally { _loadSlots.Release(); }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                // Keep the numbered button usable for unreadable previews.
                System.Diagnostics.Debug.WriteLine($"Page {page} thumbnail: {ex.Message}");
            }
        }

        private void Thumbnail_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;

            e.Handled = true;
            int page = (int)((Button)sender).Tag;
            // A click already queued navigation. Only commit a newly focused page.
            if (_lastThumbnailPage != page || PositionSlider.Value != page)
                SelectThumbnail(page);
            Hide();
        }

        private void Thumbnail_Click(object sender, RoutedEventArgs e) =>
            SelectThumbnail((int)((Button)sender).Tag);

        private void SelectThumbnail(int page)
        {
            _lastThumbnailPage = page;
            if (PositionSlider.Value == page)
                UpdateSelectedPosition(page);
            else
                PositionSlider.Value = page;
            PositionSelected?.Invoke(this, page);
        }

        private void PositionSlider_PointerCanceled(object sender, PointerRoutedEventArgs e)
        {
            if (_sliderPointerId == e.Pointer.PointerId)
            {
                _sliderPointerId = null;
            }
        }
    }
}
