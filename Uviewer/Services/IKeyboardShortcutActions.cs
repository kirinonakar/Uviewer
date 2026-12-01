using System.Threading.Tasks;
using Windows.System;

namespace Uviewer.Services
{
    public interface IKeyboardShortcutActions
    {
        bool IsColorPickerOpen { get; }
        bool IsFullscreen { get; }
        bool IsEpubMode { get; }
        bool IsTextMode { get; }
        bool IsAozoraMode { get; }
        bool IsVerticalMode { get; set; }
        bool ShouldInvertControls { get; }
        int CurrentEpubChapterIndex { get; set; }
        int EpubSpineCount { get; }
        int CurrentImageIndex { get; set; }
        int ImageEntriesCount { get; }
        object? ImagePageRepeatScope { get; }
        bool HasPdfDocument { get; }
        bool IsAboutDialogActive { get; }
        bool IsDeleteDialogOpen { get; }
        bool IsTextOptionsDialogOpen { get; }
        bool IsToolbarCustomizationDialogOpen { get; }
        bool IsSearchOverlayOpen { get; }
        bool CanSearchCurrentDocument { get; }

        bool HandleDeleteDialogKey(VirtualKey key);

        void ToggleFullscreen();
        void ToggleMaximizeRestore();
        void CloseApp();
        Task ShowEpubGoToLineDialog();
        void ToggleFont();
        void ToggleVerticalMode();
        void DecreaseTextSize();
        void IncreaseTextSize();
        void ToggleSidebar();
        void ToggleSidebarWidth();
        void ToggleTheme();
        Task LoadEpubChapterAsync(int index);
        void ToggleSideBySide();
        Task NavigateDocumentPageAsync(int direction);
        Task DisplayCurrentImageAsync();
        Task NavigateToFileAsync(bool forward);
        Task DeleteSelectedFileAsync();
        Task AddToFavoritesAsync();
        void ToggleSharpening();
        Task ShowGoToLineDialog();
        Task NavigateToParentFolderAsync();
        Task OpenFileAsync();
        void ZoomIn();
        void ZoomOut();
        void FitToWindow();
        void ZoomActual();
        void ToggleAlwaysOnTop();
        void ToggleGlobalTheme();
        void TogglePin();
        void HideAboutDialog();
        void ShowSearchOverlay();
        void HideSearchOverlay();
    }
}
