using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;
using Uviewer.Models;
using Uviewer.Renderers;
using Uviewer.Services;
using Visibility = Microsoft.UI.Xaml.Visibility;

namespace Uviewer
{
    public sealed partial class MainWindow : Window
    {
        // Image preloading for faster navigation
        private Services.ImageCacheManager _imageCache = null!;
        private WindowStateManager _windowState = null!;
        private Services.IThumbnailService _thumbnailService = null!;
        private Services.PreloadManager _preloadManager = null!;
        private Services.ImageBitmapLoader _imageBitmapLoader = null!;
        private Services.ImageDoublePageDecisionService _imageDoublePageDecisionService = null!;
        private Services.ImageStatusBarService _imageStatusBarService = null!;
        private Services.SideBySideImageLoadService _sideBySideImageLoadService = null!;
        private Services.ImageViewportNavigationService _imageViewportNavigationService = null!;
        private readonly ImageSwapChainRenderer _imageSwapChainRenderer = new();

        // Refactored Services
        private Services.WindowSettingsCoordinator _windowSettingsCoordinator = null!;
        private Services.ExplorerController _explorerController = null!;
        private Services.ExplorerSidebarController _explorerSidebarController = null!;
        private Services.BookmarkPanelController _bookmarkPanelController = null!;
        private Services.FavoritesController _favoritesController = null!;
        private Services.RecentController _recentController = null!;
        private Services.BookmarkInteractionController _bookmarkInteractionController = null!;
        private Services.IBookmarkNavigationHost _bookmarkNavigationHost = null!;
        private Services.AppSettingsService _appSettingsService = null!;
        private Services.ZoomService _zoomService = null!;
        private Services.ISharpeningService _sharpeningService = null!;
        private Services.FastNavigationService _fastNavigationService = null!;
        private IAnimatedWebpService _animatedWebpService = null!;
        private IKeyboardShortcutService _keyboardShortcutService = null!;
        private Services.TocService _tocService = null!;
        private Services.DocumentSearchService _documentSearchService = null!;
        private Services.SearchHighlightService _searchHighlightService = null!;
        private Services.DocumentSearchCoordinatorService _documentSearchCoordinatorService = null!;
        private Services.SearchOverlayService _searchOverlayService = null!;
        private Services.MainWindowSearchController _searchController = null!;
        private DocumentSearchState _documentSearchState = null!;
        private Services.DocumentSessionTracker _documentSessionTracker = null!;
        private Services.ExplorerItemLaunchService _explorerItemLaunchService = null!;
        private string? _activeSearchQuery => _documentSearchState.Query;
        private IReadOnlyList<PdfSearchHighlight> _activePdfSearchHighlights => _documentSearchState.PdfHighlights;
        private int _activePdfSearchPageIndex => _documentSearchState.PdfPageIndex;
        private int _activePdfSearchMatchIndex => _documentSearchState.PdfMatchIndex;
        private Services.ImageResourceService _imageResourceService = null!;
        private bool _isWindowClosing;
        private Services.ShutdownCoordinator _shutdownCoordinator = null!;
        private Services.LocalDocumentOpenCoordinator _localDocumentOpenCoordinator = null!;
        private Services.WebDavDocumentOpenCoordinator _webDavDocumentOpenCoordinator = null!;
        private Services.DocumentNavigationCoordinator _documentNavigationCoordinator = null!;
        private Services.ImageNavigationCoordinator _imageNavigationCoordinator = null!;
        private Services.ImageViewerController _imageViewerController = null!;
        private Services.LocalImageDocumentController _localImageDocumentController = null!;
        private Services.PdfDocumentController _pdfDocumentController = null!;
        private Services.ArchiveDocumentController _archiveDocumentController = null!;
        private Services.FileOpenController _fileOpenController = null!;
        private Services.ExternalProgramSettingsController _externalProgramSettingsController = null!;
        private Services.ExplorerItemOperationController _explorerItemOperationController = null!;
        private Services.ExplorerDocumentReleaseService _explorerDocumentReleaseService = null!;
        private Services.DocumentOpenStateQuery _documentOpenStateQuery = null!;

        // ImageResourceService를 _sharpeningService 다음에 생성해야 하므로
        // 필드 초기화 식 대신 생성자 내부에서 초기화합니다.

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

        private Services.SevenZipExtractionCoordinator _sevenZipExtraction = null!;
        private Services.ArchiveSession _archiveSession = null!;

        private void Signal7zJump()
        {
            _sevenZipExtraction.SignalJump(_currentIndex);
        }





        private Services.FavoritesService _favoritesService = null!;
        private Services.RecentService _recentService = null!;
        private bool _isColorPickerOpen;
        private Microsoft.UI.Xaml.Controls.ContentDialog? _aboutDialog;

        public async Task InitializeAsync(string? launchFilePath = null)
        {
            try
            {
                // Always load metadata first to prevent race conditions and data loss
                try
                {
                    await _favoritesService.LoadFavoritesAsync();
                }
                catch (Exception ex)
                {
                    ShowNotification($"{Strings.FavoritesTooltip}: {ex.Message}", "\uE783", "Red");
                }
                try { await _recentService.LoadRecentItemsAsync(); }
                catch (Exception ex)
                {
                    ShowNotification($"{Strings.RecentTooltip}: {ex.Message}", "\uE783", "Red");
                }
                _bookmarkInteractionController.UpdateFavoritesMenu(_fileFavoriteItems, _folderFavoriteItems);
                _bookmarkInteractionController.UpdateRecentMenu(_recentItemsList);

                if (!string.IsNullOrEmpty(launchFilePath))
                {
                    // [Priority] Process launch path
                    await ProcessLaunchPathAsync(launchFilePath);
                }
                else
                {
                    // Load Pictures folder by default if no path provided
                    _explorerSidebarController.LoadFolder(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Initialization Error: {ex}");
                if (FileNameText != null) FileNameText.Text = Strings.ErrorWithMessage(ex.Message);
                MessageBox(IntPtr.Zero, $"Initialization Error:\n{ex.Message}\n{ex.StackTrace}", "Uviewer Init Error", 0x10);
            }
        }



        public async Task HandleNewInstanceFile(string? filePath)
        {
            if (!string.IsNullOrEmpty(filePath)) _instanceFileOpenRequests++;
            try
            {
                if (!await RestoreFromTrayAsync()) return;

                if (!string.IsNullOrEmpty(filePath))
                {
                    await ProcessLaunchPathAsync(filePath);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling new instance file: {ex.Message}");
            }
            finally
            {
                if (!string.IsNullOrEmpty(filePath))
                {
                    _instanceFileOpenRequests--;
                    QueueExplorerThumbnailResume();
                }
            }
        }

        private async Task ProcessLaunchPathAsync(string launchFilePath)
        {
            try
            {
                await _localDocumentOpenCoordinator.OpenLaunchPathAsync(launchFilePath);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error processing launch path: {ex.Message}");
            }
        }

        private void LoadExplorerFolderInBackground(string folderPath)
        {
            DispatcherQueue.TryEnqueue(() => _explorerSidebarController.LoadFolder(folderPath));
        }

        public MainWindow(string? launchFilePath = null)
        {
            MainWindowComposition.Initialize(this, launchFilePath);
        }

        private Services.ShutdownContext CreateShutdownContext(bool wasPdfOpen) => new()
        {
            WasPdfOpen = wasPdfOpen,
            SaveCurrentPositionAsync = () => _bookmarkInteractionController.AddCurrentRecentAsync(true),
            SaveWindowSettings = SaveWindowSettingsForShutdown,
            StopNotificationTimer = () => _notificationTimer?.Stop(),
            StopVerticalResizeTimer = () => _documentReaderController.StopVerticalResizeTimer(),
            StopOverlayTimers = () => _overlayManager?.StopAll(),
            PreloadManager = _preloadManager,
            SearchOverlayService = _searchOverlayService,
            ImageLoadingCts = _imageLoadingCts,
            TextReaderState = _textReaderState,
            DocumentSearchState = _documentSearchState,
            ShutdownPdfResources = _pdfDocumentController.ShutdownPdfResources,
            ShutdownEpubResourcesAsync = _epubReaderController.ShutdownEpubResourcesAsync,
            FastNavigationService = _fastNavigationService,
            ImageViewportNavigationService = _imageViewportNavigationService,
            ArchiveSession = _archiveSession,
            EpubSession = _epubSession,
            ImageViewerState = _imageViewerState,
            ImageCache = _imageCache,
            ImageEntries = _imageEntries,
            SevenZipExtraction = _sevenZipExtraction,
            RecentService = _recentService,
            FavoritesService = _favoritesService,
            WebDavService = _webDavService,
            WebDavState = _webDavState,
            AnimatedWebpService = _animatedWebpService,
            RequestApplicationExit = App.RequestExit
        };

        public void ShowNotification(string message, string icon = "\uE735", string color = "Gold")
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_isHiddenToTray || _isWindowClosing) return;

                NotificationText.Text = message;
                NotificationIcon.Glyph = icon;

                if (color == "Red")
                    NotificationIcon.Foreground = new SolidColorBrush(Microsoft.UI.Colors.Red);
                else if (color == "Gold")
                    NotificationIcon.Foreground = new SolidColorBrush(Microsoft.UI.Colors.Gold);
                else
                    NotificationIcon.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);

                NotificationOverlay.Visibility = Visibility.Visible;
                _notificationTimer?.Stop();
                _notificationTimer?.Start();
            });
        }

        private void FileNameStatusHoverSurface_Tapped(object sender, TappedRoutedEventArgs e)
        {
            e.Handled = true;
            _ = AsyncEventRunner.RunAsync(ShowCurrentImageExifAsync, ShowNotification);
        }

        private void FileNameStatusHoverSurface_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            UpdateFileNameStatusHover(isPointerOver: true);
        }

        private void FileNameStatusHoverSurface_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            UpdateFileNameStatusHover(isPointerOver: false);
        }

        private async Task ShowCurrentImageExifAsync()
        {
            try
            {
                if (!CanShowStatusBarExif(out var entry))
                {
                    return;
                }

                await _imageExifDialogService.ShowAsync(
                    entry,
                    _archiveSession,
                    RootGrid.XamlRoot,
                    RootGrid.ActualTheme,
                    _imageViewerState.ImageLoadingCts?.Token ?? default);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error showing EXIF: {ex.Message}");
                ShowNotification(Strings.ExifUnavailable, "\uE783", "Red");
            }
        }

        private void UpdateFileNameStatusHover(bool isPointerOver)
        {
            FileNameStatusHoverSurface.Background = isPointerOver && CanShowStatusBarExif(out _)
                ? CreateFileNameStatusHoverBrush()
                : new SolidColorBrush(Colors.Transparent);
        }

        private bool CanShowStatusBarExif(out ImageEntry entry)
        {
            entry = null!;

            if (_imageExifDialogService == null || ImageArea.Visibility != Visibility.Visible)
            {
                return false;
            }

            bool imageCanvasVisible =
                MainCanvas.Visibility == Visibility.Visible ||
                SideBySideGrid.Visibility == Visibility.Visible;

            return imageCanvasVisible &&
                _imageExifDialogService.TryGetInspectableEntry(
                    _imageViewerState.Entries,
                    _imageViewerState.CurrentIndex,
                    out entry);
        }

        private SolidColorBrush CreateFileNameStatusHoverBrush()
        {
            var color = RootGrid.ActualTheme == ElementTheme.Dark
                ? Windows.UI.Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF)
                : Windows.UI.Color.FromArgb(0x15, 0x00, 0x00, 0x00);

            return new SolidColorBrush(color);
        }

        private void ApplyLocalization()
        {
            MainToolbar.ApplyLocalization();

            if (string.IsNullOrEmpty(_currentTextFilePath)
                && string.IsNullOrEmpty(_currentEpubFilePath)
                && !_archiveSession.HasArchive
                && _currentPdfDocument == null
                && (_imageEntries == null || _imageEntries.Count == 0))
            {
                Title = Strings.WindowTitle;
            }

            // Tooltips
            _explorerSidebarController.UpdateToggleViewButtonTooltip();
            ToolTipService.SetToolTip(ParentFolderButton, Strings.ParentFolderTooltip);
            ToolTipService.SetToolTip(SidebarFavoritesButton, Strings.FavoritesTooltip);
            ToolTipService.SetToolTip(SidebarRecentButton, Strings.RecentTooltip);
            ToolTipService.SetToolTip(BrowseFolderButton, Strings.BrowseFolderTooltip);
            ToolTipService.SetToolTip(WebDavButton, Strings.WebDavTooltip);
            ToolTipService.SetToolTip(FileNameStatusHoverSurface, Strings.ExifStatusBarTooltip);
            if (AddWebDavButton != null) AddWebDavButton.Content = Strings.AddWebDavServer;
            UpdateThemeToggleButtonTooltip();
            _searchOverlayService?.ApplyLocalization();

            // Texts
            // Only show placeholders when nothing is opened yet.
            // If a folder/WebDAV path or file is already active, keep the current text.
            if (string.IsNullOrEmpty(_currentExplorerPath) && string.IsNullOrEmpty(_currentWebDavPath))
            {
                CurrentPathBreadcrumb.Text = Strings.CurrentPathPlaceholder;
            }

            // Only show the placeholder when nothing is opened yet.
            // A text/EPUB/PDF/archive document has no image entries, so the previous
            // image-only check overwrote the file name with the placeholder whenever
            // localization was refreshed (e.g. the delayed refresh from LoadTextSettings).
            bool hasOpenDocument =
                !string.IsNullOrEmpty(_currentTextFilePath)
                || _currentTextArchiveEntryKey != null
                || !string.IsNullOrEmpty(_currentEpubFilePath)
                || _archiveSession.HasArchive
                || _currentPdfDocument != null
                || (_imageEntries != null && _imageEntries.Count > 0 && _currentIndex >= 0);

            if (!hasOpenDocument)
            {
                FileNameText.Text = Strings.FileSelectPlaceholder;
            }

            // Empty State
            if (EmptyStatePanel.Children.Count >= 3)
            {
                if (EmptyStatePanel.Children[1] is TextBlock tb1) tb1.Text = Strings.EmptyStateDrag;
                if (EmptyStatePanel.Children[2] is TextBlock tb2) tb2.Text = Strings.EmptyStateClick;
                if (EmptyStatePanel.Children.Count >= 4 && EmptyStatePanel.Children[3] is Button btn) btn.Content = Strings.EmptyStateButton;
            }

            // Overlay Texts
            FastNavText.Text = Strings.FastNavText;
            TextFastNavText.Text = Strings.TextFastNavText;

            // Menus
            if (SidebarAddToFavoritesButton != null) SidebarAddToFavoritesButton.Content = Strings.AddToFavorites;
            _explorerSidebarController.InitializeContextMenus();
            if (!string.IsNullOrEmpty(_settingsManager?.UIFontFamily))
            {
                try
                {
                    ExplorerSidebar.ApplyUiFont(new Microsoft.UI.Xaml.Media.FontFamily(_settingsManager.UIFontFamily));
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Sidebar context menu font apply error: {ex.Message}");
                }
            }

            // Favorites Pivot Headers
            if (SidebarFileFavoritesPivotItem?.Header is TextBlock fileFavoritesHeader)
                fileFavoritesHeader.Text = Strings.FavoritesFiles;
            if (SidebarFolderFavoritesPivotItem?.Header is TextBlock folderFavoritesHeader)
                folderFavoritesHeader.Text = Strings.FavoritesFolders;

            // Clear and re-populate favorites to refresh tooltips
            _bookmarkInteractionController.UpdateFavoritesMenu(_fileFavoriteItems, _folderFavoriteItems);

            // Sort Menu & Tooltip
            _explorerSidebarController.UpdateSortIcon();

            UpdateLanguageMenuCheckmark();

            if (ThumbnailSettingsTitleText != null) ThumbnailSettingsTitleText.Text = Strings.ThumbnailSettingsTitle;
            if (ThumbnailSizeLabel != null) ThumbnailSizeLabel.Text = Strings.ThumbnailSizeLabel;
            if (SidebarDefaultWidthLabel != null) SidebarDefaultWidthLabel.Text = Strings.SidebarDefaultWidthLabel;
            if (SidebarExpandedWidthLabel != null) SidebarExpandedWidthLabel.Text = Strings.SidebarExpandedWidthLabel;
            if (FolderThumbnailsCheckBox != null) FolderThumbnailsCheckBox.Content = Strings.ShowFolderThumbnailsLabel;
            _explorerSidebarController.ApplyThumbnailSettingsToControls();

            UpdateFontSettingsMenu();
            ExplorerSidebar.RefreshOverflowLabels();

            // Trigger x:Bind Refresh
            this.Bindings.Update();
        }

        private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
        {
            // 복잡한 위치/크기 추적은 매니저에게 위임합니다.
            _windowState.HandleAppWindowChanged(args);

            if (_windowState.SyncFullscreenStateFromPresenter())
            {
                ApplyFullscreenUiState();
            }

            if (args.DidPositionChange || args.DidSizeChange)
            {
                if (args.DidSizeChange)
                {
                    _imageViewerController.WindowSizeChanged();
                    _epubReaderController.TriggerEpubResize();
                    TextWindowLayoutService.EnforceMinWindowSize(sender, _windowState, _isTextMode || _isEpubMode);
                }

                // [Important] Re-focus RootGrid after window state changes (Maximize/Restore/Resize)
                // This ensures keyboard shortcuts keep working without an extra click.
                RootGrid?.Focus(FocusState.Programmatic);
            }
        }

        private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            if (_keepInTray && !_trayExitRequested && !_isWindowClosing)
            {
                args.Cancel = true;
                if (TryHideToTray()) return;
                args.Cancel = false;
            }

            // 창이 실제로 닫히면 트레이 우클릭 목록에서 이 인스턴스를 즉시 제외합니다.
            _isWindowCloseCommitted = true;
            RefreshMultiInstanceState();

            SaveWindowSettingsForShutdown();
        }

        private void SaveWindowSettingsForShutdown()
        {
            // AppWindow reports unreliable bounds while hidden or after Closed. Valid
            // visible bounds are captured before hiding and in AppWindow_Closing.
            if (_isHiddenToTray || _isWindowClosing) return;

            try
            {
                _windowSettingsCoordinator?.SaveWindowSettings();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving window settings: {ex.Message}");
            }
        }

        private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            TextWindowLayoutService.ConstrainSidebarForTextMode(
                e.NewSize,
                _isTextMode || _isEpubMode,
                _windowState.IsSidebarVisible,
                SidebarColumn);
        }

        private void Splitter_ResizeCompleted(object? sender, EventArgs e)
        {
            _windowShellController.CaptureSidebarResize();
        }

        // [추가] 텍스트를 열 때 창 크기가 작으면 800x600 크기 이상으로 강제로 늘리는 메서드
        private void EnsureMinWindowSizeForText()
        {
            TextWindowLayoutService.EnsureMinWindowSizeForText(
                AppWindow,
                RootGrid,
                _windowState,
                SidebarColumn);
        }

        #region Image Resource Helpers

        /// <summary>
        /// 현재 MainWindow 필드 값을 기반으로 ViewingContext 스냅샷을 생성합니다.
        /// 이미지 로딩·존재 확인 메서드 호출 직전에 사용합니다.
        /// </summary>
        private Services.ViewingContext CreateViewingContext() => new(
            IsEpubMode:               _isEpubMode,
            IsWebDavMode:             _isWebDavMode,
            EpubSession:              _epubSession,
            CurrentTextFilePath:      _currentTextFilePath,
            CurrentTextArchiveEntryKey: _currentTextArchiveEntryKey,
            ArchiveSession:           _archiveSession,
            CurrentWebDavItemPath:    _currentWebDavItemPath,
            ImageEntries:             _imageEntries,
            ResolveWebDavImagePath:   ResolveWebDavImagePath,
            WebDavService:            _webDavService
        );

        /// <summary>
        /// 현재 ImageOptions 설정을 SharpenParams 레코드로 변환합니다.
        /// </summary>
        private Services.SharpenParams CreateSharpenParams() => new(
            UpscaleFactor:   (float)ImageOptions.UpscaleFactor,
            SharpenAmount:   (float)ImageOptions.SharpenAmount,
            SharpenThreshold:(float)ImageOptions.SharpenThreshold,
            UnsharpAmount:   (float)ImageOptions.UnsharpAmount,
            UnsharpRadius:   (float)ImageOptions.UnsharpRadius
        );

        private async Task LoadImageResourceAndInvalidateAsync(
            string resourcePath,
            string cacheKey,
            CanvasDevice device,
            Action invalidate,
            Action? onMissing = null,
            Func<bool>? shouldKeepLoadedBitmap = null)
        {
            var bitmap = await _imageResourceService.LoadAsync(
                cacheKey,
                resourcePath,
                device,
                CreateViewingContext(),
                _sharpenEnabled,
                CreateSharpenParams(),
                shouldKeepLoadedBitmap);

            if (bitmap != null)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (shouldKeepLoadedBitmap != null && !shouldKeepLoadedBitmap()) return;
                    invalidate();
                });
            }
            else
            {
                onMissing?.Invoke();
            }
        }

        #endregion

        #region Fullscreen

        private void FullscreenButton_Click(object sender, RoutedEventArgs e)
        {
            ToggleFullscreen();
        }

        private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
        {
            RequestWindowClose();
        }

        private void RequestWindowClose()
        {
            if (TryHideToTray()) return;

            _shutdownCoordinator.RequestClose(Close);
        }

        private void AboutMenu_Click(object sender, RoutedEventArgs e)
        {
            _ = ShowAboutDialog();
        }

        private async Task ShowAboutDialog()
        {
            try
            {
                var dialog = new AboutDialog
                {
                    XamlRoot = RootGrid.XamlRoot,
                    RequestedTheme = RootGrid.ActualTheme
                };

                _aboutDialog = dialog;
                await dialog.ShowAsync();
                _aboutDialog = null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error showing About dialog: {ex.Message}");
            }
        }

        private void ToggleFullscreen()
        {
            _windowShellController.ToggleFullscreen();
        }

        private void ApplyFullscreenUiState()
        {
            _windowShellController.ApplyFullscreenUiState();
        }

        private void ToggleMaximizeRestore()
        {
            _windowShellController.ToggleMaximizeRestore();
        }


        private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            _windowShellController.HandlePointerMoved(e);
        }

        private void RootGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Focus RootGrid whenever it is clicked directly or via transparent child
            RootGrid.Focus(FocusState.Programmatic);
        }

        private void RootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _windowShellController.HandlePointerExited();
        }


        // Unified Touch Handler for Text, Aozora, and Epub modes
        private void HandleSmartTouchNavigation(PointerRoutedEventArgs e, Action prevAction, Action nextAction)
        {
            _windowShellController.HandleSmartTouchNavigation(e, ShouldInvertControls, prevAction, nextAction);
        }

        #endregion


        private void PinButton_Click(object sender, RoutedEventArgs e)
        {
            TogglePin();
        }

        private void TogglePin()
        {
            _windowShellController.TogglePin();
        }

        private void AlwaysOnTopButton_Click(object sender, RoutedEventArgs e)
        {
            ToggleAlwaysOnTop();
        }

        private void ToggleAlwaysOnTop()
        {
            _windowShellController.ToggleAlwaysOnTop();
        }

        private void GlobalThemeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            _windowShellController.ToggleGlobalTheme();
        }

        internal void SetTheme(ElementTheme theme)
        {
            _windowShellController.SetTheme(theme);
        }

        private void InvalidateThemeTargets()
        {
            if (_isVerticalMode && VerticalTextCanvas != null) VerticalTextCanvas.Invalidate();
            if (_isEpubMode && EpubTextCanvas != null) EpubTextCanvas.Invalidate();
            if (_isAozoraMode && AozoraTextCanvas != null) AozoraTextCanvas.Invalidate();
            if (MainCanvas != null) MainCanvas.Invalidate();
        }

        private void UpdateThemeToggleButtonTooltip()
        {
            _windowShellController.UpdateThemeToggleButtonTooltip();
        }



        #region Win2D Canvas Event Handlers

        private void MainCanvas_CreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args)
        {
            // Resources will be created as needed
        }

        private void MainCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
        {
            if (TryDrawMainSwapChain()) return;

            double panY = _imageViewportNavigationService.PanY;
            int displayedIndex = _currentPdfDocument != null
                ? _imageViewportNavigationService.DisplayedPdfPageIndex : _currentIndex;

            ImageCanvasRenderer.DrawMainCanvas(
                sender,
                args,
                _currentBitmap,
                _imageEntries,
                _imageCache,
                displayedIndex,
                _zoomLevel,
                _currentPdfDocument != null,
                _isCurrentViewSideBySide,
                _sharpenEnabled,
                _isAnimatedFrameActive,
                _imageViewportNavigationService.PanX,
                ref panY);
            _imageViewportNavigationService.PanY = panY;

            PdfSearchHighlightRenderer.Draw(
                sender,
                args,
                _currentBitmap,
                _currentPdfDocument != null,
                displayedIndex,
                _zoomLevel,
                _imageViewportNavigationService.PanX,
                _imageViewportNavigationService.PanY,
                _activePdfSearchPageIndex,
                _activePdfSearchHighlights,
                _activePdfSearchMatchIndex);

            _imageViewerController.SyncPdfTextSelection(_currentPdfPath, displayedIndex);

            PdfTextSelectionRenderer.Draw(
                sender,
                args,
                _currentBitmap,
                _imageCache,
                _imageEntries.Count,
                _currentPdfDocument != null,
                displayedIndex,
                _zoomLevel,
                _imageViewportNavigationService.PanX,
                _imageViewportNavigationService.PanY,
                _imageViewerController.PdfSelectionPageIndex,
                _imageViewerController.PdfSelectionHighlights);
        }

        private bool TryPresentAnimatedFrame() =>
            _isAnimatedFrameActive && TryDrawMainSwapChain();

        private bool TryDrawMainSwapChain()
        {
            if (_isWindowClosing || _isHiddenToTray) return false;

            double panY = _imageViewportNavigationService.PanY;
            bool presented = _imageSwapChainRenderer.DrawMain(
                HdrMainCanvas,
                MainCanvas,
                _currentBitmap,
                _isHdrOutputActive,
                _imageEntries,
                _imageCache,
                _currentIndex,
                _zoomLevel,
                _isCurrentViewSideBySide,
                _sharpenEnabled,
                _isAnimatedFrameActive,
                // Opaque presentation prevents the old CanvasControl still
                // image from showing through transparent WebP/GIF pixels.
                ImageArea.Background is SolidColorBrush background
                    ? background.Color : Microsoft.UI.Colors.Black,
                _imageViewportNavigationService.PanX,
                ref panY);
            if (presented) _imageViewportNavigationService.PanY = panY;
            return presented;
        }

        private void LeftCanvas_CreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args)
        {
            // Resources will be created as needed
        }

        private void LeftCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
        {
            if (_imageSwapChainRenderer.DrawSide(
                HdrLeftCanvas,
                sender,
                _leftBitmap,
                _isHdrOutputActive,
                _zoomLevel,
                alignRight: true))
                return;

            ImageCanvasRenderer.DrawSideCanvas(sender, args, _leftBitmap, _zoomLevel, alignRight: true);
        }

        private void RightCanvas_CreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args)
        {
            // Resources will be created as needed
        }

        private void RightCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
        {
            if (_imageSwapChainRenderer.DrawSide(
                HdrRightCanvas,
                sender,
                _rightBitmap,
                _isHdrOutputActive,
                _zoomLevel,
                alignRight: false))
                return;

            ImageCanvasRenderer.DrawSideCanvas(sender, args, _rightBitmap, _zoomLevel, alignRight: false);
        }

        #endregion

    }
}
