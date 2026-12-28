using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Microsoft.Windows.ApplicationModel.Resources;

namespace Uviewer
{
    public static class Strings
    {
        // Keep MRT failures out of the static initializer: a failed type initializer
        // would make every subsequent x:Bind to Strings fail for this process.
        private static ResourceLoader? _loader = CreateLoader();
        private static readonly Lazy<Dictionary<string, string>> FallbackStrings = new(LoadFallbackStrings);

        private static ResourceLoader? CreateLoader()
        {
            try
            {
                return new ResourceLoader();
            }
            catch (Exception ex)
            {
                Services.StartupDiagnostics.Record("Creating language resource loader", ex);
                return null;
            }
        }

        private static Dictionary<string, string> LoadFallbackStrings()
        {
            var strings = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                // Embedded in the assembly so Store language resource selection cannot remove it.
                using var stream = typeof(Strings).Assembly.GetManifestResourceStream("Uviewer.FallbackStrings.resw");
                if (stream != null)
                {
                    foreach (var entry in XDocument.Load(stream).Root!.Elements("data"))
                    {
                        if (entry.Attribute("name")?.Value is string name && entry.Element("value")?.Value is string value)
                            strings[name] = value;
                    }
                }
            }
            catch (Exception ex)
            {
                Services.StartupDiagnostics.Record("Loading fallback language strings", ex);
            }
            return strings;
        }

        private static string GetString(string key)
        {
            try
            {
                string? value = _loader?.GetString(key);
                if (!string.IsNullOrEmpty(value)) return value;
            }
            catch
            {
                // A missing language candidate must not prevent the UI from loading.
            }
            return FallbackStrings.Value.TryGetValue(key, out string? fallback) ? fallback : key;
        }

        // Tooltips & General Strings
        public static string ToggleSidebarTooltip => GetString("ToggleSidebarTooltip");
        public static string OpenFileTooltip => GetString("OpenFileTooltip");
        public static string OpenFolderTooltip => GetString("OpenFolderTooltip");
        public static string ZoomOutTooltip => GetString("ZoomOutTooltip");
        public static string ZoomInTooltip => GetString("ZoomInTooltip");
        public static string ZoomFitTooltip => GetString("ZoomFitTooltip");
        public static string ZoomActualTooltip => GetString("ZoomActualTooltip");
        public static string SharpenTooltip => GetString("SharpenTooltip");
        public static string SideBySideTooltip => GetString("SideBySideTooltip");
        public static string NextImageSideTooltip => GetString("NextImageSideTooltip");
        public static string PrevFileTooltip => GetString("PrevFileTooltip");
        public static string NextFileTooltip => GetString("NextFileTooltip");
        public static string PrevPageTooltip => GetString("PrevPageTooltip");
        public static string NextPageTooltip => GetString("NextPageTooltip");
        public static string AozoraTooltip => GetString("AozoraTooltip");
        public static string FontTooltip => GetString("FontTooltip");
        public static string GoToPageTooltip => GetString("GoToPageTooltip");
        public static string PdfGoToPageTooltip => GetString("PdfGoToPageTooltip");
        public static string PageThumbnails => GetString("PageThumbnails");
        public static string GoToPageTitle => GetString("GoToPageTitle");
        public static string SearchPlaceholder => GetString("SearchPlaceholder");
        public static string SearchPreviousTooltip => GetString("SearchPreviousTooltip");
        public static string SearchNextTooltip => GetString("SearchNextTooltip");
        public static string SearchNoMatches => GetString("SearchNoMatches");
        public static string SearchSearching => GetString("SearchSearching");
        public static string SearchUnavailable => GetString("SearchUnavailable");
        public static string TextSizeDownTooltip => GetString("TextSizeDownTooltip");
        public static string TextSizeUpTooltip => GetString("TextSizeUpTooltip");
        public static string VerticalTooltip => GetString("VerticalTooltip");
        public static string ThemeTooltip => GetString("ThemeTooltip");
        public static string FullscreenTooltip => GetString("FullscreenTooltip");
        public static string CloseWindowTooltip => GetString("CloseWindowTooltip");
        public static string ToggleViewTooltip => GetString("ToggleViewTooltip");
        public static string ListViewTooltip => GetString("ListViewTooltip");
        public static string RightClickSettingsHint => GetString("RightClickSettingsHint");
        public static string ThumbnailSettingsTitle => GetString("ThumbnailSettingsTitle");
        public static string ThumbnailSizeLabel => GetString("ThumbnailSizeLabel");
        public static string ShowFolderThumbnailsLabel => GetString("ShowFolderThumbnailsLabel");
        public static string SidebarDefaultWidthLabel => GetString("SidebarDefaultWidthLabel");
        public static string SidebarExpandedWidthLabel => GetString("SidebarExpandedWidthLabel");
        public static string ExplorerFilterPlaceholder => GetString("ExplorerFilterPlaceholder");
        public static string ExplorerFilterKindLabel => GetString("ExplorerFilterKindLabel");
        public static string ExplorerFilterAll => GetString("ExplorerFilterAll");
        public static string ExplorerFilterImages => GetString("ExplorerFilterImages");
        public static string ExplorerFilterText => GetString("ExplorerFilterText");
        public static string ExplorerFilterArchives => GetString("ExplorerFilterArchives");
        public static string ExplorerFilterFolders => GetString("ExplorerFilterFolders");
        public static string ExplorerFilterClear => GetString("ExplorerFilterClear");
        public static string ExplorerFilterNoMatches => GetString("ExplorerFilterNoMatches");
        public static string ParentFolderTooltip => GetString("ParentFolderTooltip");
        public static string RecentTooltip => GetString("RecentTooltip");
        public static string NoRecentFiles => GetString("NoRecentFiles");
        public static string FavoritesTooltip => GetString("FavoritesTooltip");
        public static string NoFavorites => GetString("NoFavorites");
        public static string FavoritesFiles => GetString("FavoritesFiles");
        public static string FavoritesFolders => GetString("FavoritesFolders");
        public static string PinFavorite => GetString("PinFavorite");
        public static string UnpinFavorite => GetString("UnpinFavorite");
        public static string RemoveFavorite => GetString("RemoveFavorite");
        public static string ProgressLabel => GetString("ProgressLabel");
        public static string TocTooltip => GetString("TocTooltip");
        public static string TocTitle => GetString("TocTitle");
        public static string NoTocContent => GetString("NoTocContent");
        public static string BrowseFolderTooltip => GetString("BrowseFolderTooltip");
        public static string SettingsTooltip => GetString("SettingsTooltip");
        public static string LightModeTooltip => GetString("LightModeTooltip");
        public static string DarkModeTooltip => GetString("DarkModeTooltip");
        public static string ChangeFont => GetString("ChangeFont");
        public static string FontSelectionTitle => GetString("FontSelectionTitle");
        public static string FontSearchPlaceholder => GetString("FontSearchPlaceholder");
        public static string ChangeColors => GetString("ChangeColors");
        public static string BackgroundColor => GetString("BackgroundColor");
        public static string TextColor => GetString("TextColor");
        public static string Hue => GetString("Hue");
        public static string Saturation => GetString("Saturation");
        public static string Lightness => GetString("Lightness");
        public static string Preview => GetString("Preview");
        public static string MatchControlDirection => GetString("MatchControlDirection");
        public static string FastNavigation => GetString("FastNavigation");
        public static string MatchControlDirectionTooltip => GetString("MatchControlDirectionTooltip");
        public static string AllowMultipleInstances => GetString("AllowMultipleInstances");
        public static string AllowMultipleInstancesTooltip => GetString("AllowMultipleInstancesTooltip");
        public static string KeepInTray => GetString("KeepInTray");
        public static string KeepInTrayTooltip => GetString("KeepInTrayTooltip");
        public static string KeepInTrayRestartTitle => GetString("KeepInTrayRestartTitle");
        public static string KeepInTrayRestartMessage => GetString("KeepInTrayRestartMessage");
        public static string KeepInTrayRestartNow => GetString("KeepInTrayRestartNow");
        public static string KeepInTrayRestartCancel => GetString("KeepInTrayRestartCancel");
        public static string TrayOpen => GetString("TrayOpen");
        public static string TrayExit => GetString("TrayExit");
        public static string CurrentPathPlaceholder => GetString("CurrentPathPlaceholder");
        public static string EmptyStateDrag => GetString("EmptyStateDrag");
        public static string EmptyStateClick => GetString("EmptyStateClick");
        public static string EmptyStateButton => GetString("EmptyStateButton");
        public static string FastNavText => GetString("FastNavText");
        public static string TextFastNavText => GetString("TextFastNavText");
        public static string LastPageReached => GetString("LastPageReached");
        public static string CalculatingPages => GetString("CalculatingPages");
        public static string Paginating => GetString("Paginating");
        public static string FileSelectPlaceholder => GetString("FileSelectPlaceholder");
        public static string LoadImageError => GetString("LoadImageError");
        public static string AddedToFavoritesNotification => GetString("AddedToFavoritesNotification");
        public static string FavoritePositionUpdatedNotification => GetString("FavoritePositionUpdatedNotification");
        public static string Loading => GetString("Loading");
        public static string AddToFavorites => GetString("AddToFavorites");
        public static string AddToFavoritesContext => GetString("AddToFavoritesContext");
        public static string DialogTitle => GetString("DialogTitle");
        public static string EpubNavigationTitle => GetString("EpubNavigationTitle");
        public static string ChapterLabel => GetString("ChapterLabel");
        public static string LineLabel => GetString("LineLabel");
        public static string DialogPrimary => GetString("DialogPrimary");
        public static string DialogClose => GetString("DialogClose");
        public static string EncodingMenu => GetString("EncodingMenu");
        public static string EncAuto => GetString("EncAuto");
        public static string EncUtf8 => GetString("EncUtf8");
        public static string EncEucKr => GetString("EncEucKr");
        public static string EncSjis => GetString("EncSjis");
        public static string EncJohab => GetString("EncJohab");
        public static string EncJis => GetString("EncJis");
        public static string EncGb18030 => GetString("EncGb18030");
        public static string EncGbk => GetString("EncGbk");
        public static string EncBig5 => GetString("EncBig5");
        public static string WebDavTooltip => GetString("WebDavTooltip");
        public static string AddWebDavServer => GetString("AddWebDavServer");
        public static string WebDavServerName => GetString("WebDavServerName");
        public static string WebDavAddress => GetString("WebDavAddress");
        public static string WebDavPort => GetString("WebDavPort");
        public static string WebDavId => GetString("WebDavId");
        public static string WebDavPassword => GetString("WebDavPassword");
        public static string WebDavSave => GetString("WebDavSave");
        public static string WebDavCancel => GetString("WebDavCancel");
        public static string WebDavConnect => GetString("WebDavConnect");
        public static string WebDavCertificateWarningTitle => GetString("WebDavCertificateWarningTitle");
        public static string WebDavConnectionCancelled => GetString("WebDavConnectionCancelled");
        public static string WebDavConnecting => GetString("WebDavConnecting");
        public static string WebDavConnectionFailed => GetString("WebDavConnectionFailed");
        public static string RequiredFieldsMissing => GetString("RequiredFieldsMissing");
        public static string WebDavDownloadFailed => GetString("WebDavDownloadFailed");
        public static string WebDavRemotePathEmpty => GetString("WebDavRemotePathEmpty");
        public static string ArchiveNoImages => GetString("ArchiveNoImages");
        public static string FolderNoImages => GetString("FolderNoImages");
        public static string PdfNoPages => GetString("PdfNoPages");
        public static string PdfPasswordTitle => GetString("PdfPasswordTitle");
        public static string PdfPasswordWrong => GetString("PdfPasswordWrong");
        public static string PdfPasswordPlaceholder => GetString("PdfPasswordPlaceholder");
        public static string PdfPasswordOpen => GetString("PdfPasswordOpen");
        public static string PdfPasswordCancelled => GetString("PdfPasswordCancelled");
        public static string WebDavNotConnected => GetString("WebDavNotConnected");
        public static string ApplicationDescription => GetString("ApplicationDescription");
        public static string WindowTitle => GetString("WindowTitle");
        public static string LanguageSelection => GetString("LanguageSelection");
        public static string LanguageAuto => GetString("LanguageAuto");
        public static string LanguageKorean => GetString("LanguageKorean");
        public static string LanguageEnglish => GetString("LanguageEnglish");
        public static string LanguageJapanese => GetString("LanguageJapanese");
        public static string LanguageChineseSimplified => GetString("LanguageChineseSimplified");
        public static string LanguageChineseTraditional => GetString("LanguageChineseTraditional");
        public static string LanguageVietnamese => GetString("LanguageVietnamese");
        public static string ChangeUiFont => GetString("ChangeUiFont");
        public static string UIFontSelectionTitle => GetString("UIFontSelectionTitle");
        public static string PinTooltip => GetString("PinTooltip");
        public static string AlwaysOnTopTooltip => GetString("AlwaysOnTopTooltip");
        public static string AutoDoublePageForArchive => GetString("AutoDoublePageForArchive");
        public static string FolderEmpty => GetString("FolderEmpty");
        public static string SortByNameTooltip => GetString("SortByNameTooltip");
        public static string SortByDateDescTooltip => GetString("SortByDateDescTooltip");
        public static string SortByDateAscTooltip => GetString("SortByDateAscTooltip");
        public static string ExifStatusBarTooltip => GetString("ExifStatusBarTooltip");
        public static string ExifDialogTitle => GetString("ExifDialogTitle");
        public static string ExifUnavailable => GetString("ExifUnavailable");
        public static string ExifNoImageSelected => GetString("ExifNoImageSelected");
        public static string ExifNoMetadata => GetString("ExifNoMetadata");
        public static string ExifFileName => GetString("ExifFileName");
        public static string ExifFilePath => GetString("ExifFilePath");
        public static string ExifFileSize => GetString("ExifFileSize");
        public static string ExifModified => GetString("ExifModified");
        public static string ExifDimensions => GetString("ExifDimensions");
        public static string ExifImageFormat => GetString("ExifImageFormat");
        public static string ExifDateTaken => GetString("ExifDateTaken");
        public static string ExifCameraMaker => GetString("ExifCameraMaker");
        public static string ExifCameraModel => GetString("ExifCameraModel");
        public static string ExifOrientation => GetString("ExifOrientation");
        public static string ExifLatitude => GetString("ExifLatitude");
        public static string ExifLongitude => GetString("ExifLongitude");
        public static string ExifTitle => GetString("ExifTitle");
        public static string ExifRating => GetString("ExifRating");
        public static string ExifKeywords => GetString("ExifKeywords");
        public static string ExifExposureTime => GetString("ExifExposureTime");
        public static string ExifFNumber => GetString("ExifFNumber");
        public static string ExifIso => GetString("ExifIso");
        public static string ExifFocalLength => GetString("ExifFocalLength");
        public static string ExifCloseButton => GetString("ExifCloseButton");
        public static string About => GetString("About");
        public static string AboutTitle => GetString("AboutTitle");
        public static string Close => GetString("CloseWindowTooltip").Replace("(Esc)", "").Trim();
        public static string FileNotFound => GetString("FileNotFound");
        public static string ExternalProgramSettings => GetString("ExternalProgramSettings");
        public static string ExternalProgramPathDescription => GetString("ExternalProgramPathDescription");
        public static string ExternalProgramPathPlaceholder => GetString("ExternalProgramPathPlaceholder");
        public static string ExternalProgramBrowseButton => GetString("ExternalProgramBrowseButton");
        public static string ExternalProgramSaveButton => GetString("ExternalProgramSaveButton");
        public static string ToolbarCustomization => GetString("ToolbarCustomization");
        public static string MoreCommandsTooltip => GetString("MoreCommandsTooltip");
        public static string ToolbarCustomizationDescription => GetString("ToolbarCustomizationDescription");
        public static string ToolbarApply => GetString("ToolbarApply");
        public static string ToolbarLeft => GetString("ToolbarLeft");
        public static string ToolbarRight => GetString("ToolbarRight");
        public static string ToolbarVisible => GetString("ToolbarVisible");
        public static string ToolbarMoveUp => GetString("ToolbarMoveUp");
        public static string ToolbarMoveDown => GetString("ToolbarMoveDown");
        public static string ToolbarMoveLeft => GetString("ToolbarMoveLeft");
        public static string ToolbarMoveRight => GetString("ToolbarMoveRight");
        public static string ExplorerOpenExternal => GetString("ExplorerOpenExternal");
        public static string ExplorerOpenDefault => GetString("ExplorerOpenDefault");
        public static string ExplorerOpenInWindowsExplorer => GetString("ExplorerOpenInWindowsExplorer");
        public static string ExplorerRefresh => GetString("ExplorerRefresh");
        public static string ExplorerRename => GetString("ExplorerRename");
        public static string ExplorerDelete => GetString("ExplorerDelete");
        public static string RenamePrimary => GetString("RenamePrimary");
        public static string TextOptions => GetString("TextOptions");
        public static string TextWrapLength => GetString("TextWrapLength");
        public static string TextAlignmentLabel => GetString("TextAlignmentLabel");
        public static string TextAlignLeft => GetString("TextAlignLeft");
        public static string TextAlignCenter => GetString("TextAlignCenter");
        public static string TextAlignRight => GetString("TextAlignRight");
        public static string TextOptionsApply => GetString("TextOptionsApply");
        public static string TextOptionsHint => GetString("TextOptionsHint");
        public static string TextHorizontalTwoColumns => GetString("TextHorizontalTwoColumns");
        public static string TextHorizontalTwoColumnsHint => GetString("TextHorizontalTwoColumnsHint");
        public static string Cancel => GetString("DialogClose");
        public static string DeletePrimary => GetString("DeletePrimary");
        public static string InvalidFileName => GetString("InvalidFileName");
        public static string FileNameAlreadyExists => GetString("FileNameAlreadyExists");
        public static string RenameSucceeded => GetString("RenameSucceeded");
        public static string MovedToRecycleBin => GetString("MovedToRecycleBin");
        public static string ExternalProgramPathRequired => GetString("ExternalProgramPathRequired");

        // Sharpen & Upscale
        public static string SharpenSettingsTitle => GetString("SharpenSettingsTitle");
        public static string UpscaleFactorLabel => GetString("UpscaleFactorLabel");
        public static string SharpenAmountLabel => GetString("SharpenAmountLabel");
        public static string SharpenThresholdLabel => GetString("SharpenThresholdLabel");
        public static string UnsharpAmountLabel => GetString("UnsharpAmountLabel");
        public static string UnsharpRadiusLabel => GetString("UnsharpRadiusLabel");
        public static string ResetButton => GetString("ResetButton");

        public static string DefaultFont1Label => GetString("DefaultFont1Label");
        public static string DefaultFont2Label => GetString("DefaultFont2Label");
        public static string FontSelectionSlotTitle(int slot) => string.Format(GetString("FontSelectionSlotTitle"), slot);

        public static void Reload()
        {
            _loader = CreateLoader();
        }

        // Methods
        public static string LineInfo(int cur, int total) => string.Format(GetString("LineInfo"), cur, total);
        public static string SearchMatchCounter(int cur, int total) => string.Format(GetString("SearchMatchCounter"), cur, total);
        public static string EpubLoadError(string msg) => string.Format(GetString("EpubLoadError"), msg);
        public static string EpubParseError(string msg) => string.Format(GetString("EpubParseError"), msg);
        public static string EpubPageInfo(int p, int tp, int l, int tl, int c, int tc) => string.Format(GetString("EpubPageInfo"), p, tp, l, tl, c, tc);
        public static string ExternalProgramMenuWithName(string name) => string.Format(GetString("ExternalProgramMenuWithName"), name);
        public static string ExternalProgramConfiguredNotification(string name) => string.Format(GetString("ExternalProgramConfiguredNotification"), name);
        public static string ExternalProgramLaunchFailed(string msg) => string.Format(GetString("ExternalProgramLaunchFailed"), msg);
        public static string DefaultProgramLaunchFailed(string msg) => string.Format(GetString("DefaultProgramLaunchFailed"), msg);
        public static string ExplorerOpenFailed(string msg) => string.Format(GetString("ExplorerOpenFailed"), msg);
        public static string DeleteConfirmation(string name) => string.Format(GetString("DeleteConfirmation"), name);
        public static string RenameFailed(string msg) => string.Format(GetString("RenameFailed"), msg);
        public static string DeleteFailed(string msg) => string.Format(GetString("DeleteFailed"), msg);
        public static string ErrorWithMessage(string msg) => string.Format(GetString("ErrorWithMessage"), msg);
        public static string ImageLoadFailed(string msg) => string.Format(GetString("ImageLoadFailed"), msg);
        public static string ArchiveOpenFailed(string msg) => string.Format(GetString("ArchiveOpenFailed"), msg);
        public static string TextLoadFailed(string msg) => string.Format(GetString("TextLoadFailed"), msg);
        public static string ArchiveTextLoadFailed(string msg) => string.Format(GetString("ArchiveTextLoadFailed"), msg);
        public static string PdfOpenFailed(string msg) => string.Format(GetString("PdfOpenFailed"), msg);
        public static string PdfPasswordPromptForFile(string fileName) => string.Format(GetString("PdfPasswordPrompt"), fileName);
        public static string FileOpenFailed(string msg) => string.Format(GetString("FileOpenFailed"), msg);
        public static string WebDavError(string msg) => string.Format(GetString("WebDavError"), msg);
        public static string WebDavServerSaved(string name) => string.Format(GetString("WebDavServerSaved"), name);
        public static string WebDavServerDeleted(string name) => string.Format(GetString("WebDavServerDeleted"), name);
        public static string WebDavServerConnected(string name) => string.Format(GetString("WebDavServerConnected"), name);
        public static string WebDavCertificateWarning(string name) => string.Format(GetString("WebDavCertificateWarning"), name);
        public static string WebDavFavoriteOpenFailed(string msg) => string.Format(GetString("WebDavFavoriteOpenFailed"), msg);
        public static string WebDavRecentOpenFailed(string msg) => string.Format(GetString("WebDavRecentOpenFailed"), msg);
        public static string ChapterNumber(int number) => string.Format(GetString("ChapterNumber"), number);
        public static string FileTypeDescription(string extension) => string.Format(GetString("FileTypeDescription"), extension);
        public static string TextSelectionCopied => GetString("TextSelectionCopied");
    }
}
