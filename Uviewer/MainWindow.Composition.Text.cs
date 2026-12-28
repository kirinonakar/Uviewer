using Uviewer.Services;

namespace Uviewer
{
    public sealed partial class MainWindow
    {
        private static partial class MainWindowComposition
        {
            private static class TextFeatureComposition
            {
                public static void Initialize(MainWindow window)
                {
                    SearchFeatureComposition.Initialize(window);
                    window._documentReaderController = new DocumentReaderController(
                        new DocumentReaderDependencies(
                            new ReaderAppStateHostAdapter(window),
                            new TextReaderViewHostAdapter(window),
                            new ReaderImageNavigationHostAdapter(window),
                            new ReaderEpubNavigationHostAdapter(window),
                            new DocumentSearchHostAdapter(window),
                            new ReaderLibraryHostAdapter(window)));
                    window._textDialogService.GetPageThumbnailSize = () => window._pageThumbnailSize;
                    window._textDialogService.SetPageThumbnailSize = size =>
                    {
                        window._pageThumbnailSize = size;
                        window._windowSettingsCoordinator.SaveWindowSettings();
                    };
                    window._textDialogService.GetShowPageThumbnails = () => window._showPageThumbnails;
                    window._textDialogService.SetShowPageThumbnails = show =>
                    {
                        window._showPageThumbnails = show;
                        window._windowSettingsCoordinator.SaveWindowSettings();
                    };
                    window._searchOverlayService = new SearchOverlayService(
                        window._searchController.SearchCurrentDocumentAsync,
                        window._searchController.NavigateToMatchAsync,
                        window._searchController.GetCurrentPosition,
                        window._searchController.SetActiveQuery);
                    window.LoadTextSettings();
                }
            }
        }
    }
}
