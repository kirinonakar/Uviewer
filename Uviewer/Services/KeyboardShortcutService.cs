using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Windows.System;
using Windows.UI.Core;

namespace Uviewer.Services
{
    public class KeyboardShortcutService : IKeyboardShortcutService
    {
        private static readonly TimeSpan ImageRepeatInterval = TimeSpan.FromMilliseconds(170);
        private static readonly TimeSpan MinimumImageDisplayTime = TimeSpan.FromMilliseconds(100);
        private readonly ShortcutRouter _router;
        private readonly KeyboardShortcutFeatureController _featureController;
        private ImagePageKeyPress? _imagePageKeyPress;

        private sealed record ImagePageKeyPress(VirtualKey Key, object Scope, Task FirstTurn)
        {
            public bool IsRepeating { get; set; }
        }

        public KeyboardShortcutService()
            : this(new ShortcutRouter(), new KeyboardShortcutFeatureController())
        {
        }

        internal KeyboardShortcutService(ShortcutRouter router, KeyboardShortcutFeatureController featureController)
        {
            _router = router;
            _featureController = featureController;
        }

        public async Task HandlePreviewKeyDownAsync(object sender, KeyRoutedEventArgs e, IKeyboardShortcutActions actions)
        {
            bool isRepeat = e.KeyStatus.WasKeyDown;
            if (!isRepeat) StopImagePageRepeat();

            if (actions.HandleDeleteDialogKey(e.Key))
            {
                e.Handled = true;
                return;
            }

            if (IsTextInput(e.OriginalSource))
            {
                if (_imagePageKeyPress?.Key == e.Key) StopImagePageRepeat();
                return;
            }

            var input = new ShortcutInput(e.Key, IsCtrlPressed());
            var context = CreateContext(actions);
            if (!_router.TryRoutePreviewKeyDown(input, context, out var route))
            {
                return;
            }

            e.Handled = true;
            if (route.Command == AppCommand.NavigateDocumentPage && actions.ImagePageRepeatScope is { } scope)
            {
                if (!isRepeat)
                {
                    var firstTurn = actions.NavigateDocumentPageAsync(route.Direction);
                    _imagePageKeyPress = new ImagePageKeyPress(e.Key, scope, firstTurn);
                    await firstTurn;
                }
                else if (_imagePageKeyPress is { IsRepeating: false } press &&
                    press.Key == e.Key && ReferenceEquals(press.Scope, scope))
                {
                    await RepeatImagePageAsync(press, route.Direction, actions);
                }
                return;
            }

            await _featureController.ExecuteAsync(route, actions);
        }

        public void HandlePreviewKeyUp(KeyRoutedEventArgs e)
        {
            if (_imagePageKeyPress?.Key == e.Key) StopImagePageRepeat();
        }

        public void StopImagePageRepeat() => _imagePageKeyPress = null;

        private async Task RepeatImagePageAsync(ImagePageKeyPress press, int direction, IKeyboardShortcutActions actions)
        {
            // Let Windows decide when a tap becomes a hold, then pace page turns independently.
            press.IsRepeating = true;
            try
            {
                bool firstTurnIsPending = !press.FirstTurn.IsCompleted;
                await press.FirstTurn;
                if (firstTurnIsPending) await Task.Delay(MinimumImageDisplayTime);

                while (ReferenceEquals(_imagePageKeyPress, press) &&
                    ReferenceEquals(press.Scope, actions.ImagePageRepeatScope) && IsKeyDown(press.Key))
                {
                    long started = Stopwatch.GetTimestamp();
                    await actions.NavigateDocumentPageAsync(direction);
                    var delay = ImageRepeatInterval - Stopwatch.GetElapsedTime(started);
                    await Task.Delay(delay > MinimumImageDisplayTime ? delay : MinimumImageDisplayTime);
                }
            }
            catch (Exception ex)
            {
                StartupDiagnostics.Record("Repeating image page shortcut", ex);
            }
            finally
            {
                if (ReferenceEquals(_imagePageKeyPress, press)) StopImagePageRepeat();
            }
        }

        public async Task HandleKeyDownAsync(object sender, KeyRoutedEventArgs e, IKeyboardShortcutActions actions)
        {
            if (e.Handled || IsTextInput(e.OriginalSource))
            {
                return;
            }

            var input = new ShortcutInput(e.Key, IsCtrlPressed());
            var context = CreateContext(actions);
            if (!_router.TryRouteKeyDown(input, context, out var route))
            {
                return;
            }

            e.Handled = true;
            await _featureController.ExecuteAsync(route, actions);
        }

        internal static bool IsTextInput(object originalSource)
        {
            // Input templates can raise key events from a child element. Dialogs
            // and their controls own keys, including Escape and slider arrows.
            var source = originalSource as DependencyObject;
            while (source != null)
            {
                if (source is TextBox or PasswordBox or NumberBox or ComboBox or ComboBoxItem or ContentDialog)
                {
                    return true;
                }
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        private static bool IsCtrlPressed() => IsKeyDown(VirtualKey.Control);

        private static bool IsKeyDown(VirtualKey key)
        {
            return Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key)
                .HasFlag(CoreVirtualKeyStates.Down);
        }

        private static ShortcutContext CreateContext(IKeyboardShortcutActions actions)
        {
            return new ShortcutContext
            {
                IsColorPickerOpen = actions.IsColorPickerOpen,
                IsFullscreen = actions.IsFullscreen,
                IsEpubMode = actions.IsEpubMode,
                IsTextMode = actions.IsTextMode,
                IsAozoraMode = actions.IsAozoraMode,
                IsVerticalMode = actions.IsVerticalMode,
                ShouldInvertControls = actions.ShouldInvertControls,
                CurrentEpubChapterIndex = actions.CurrentEpubChapterIndex,
                EpubSpineCount = actions.EpubSpineCount,
                CurrentImageIndex = actions.CurrentImageIndex,
                ImageEntriesCount = actions.ImageEntriesCount,
                HasPdfDocument = actions.HasPdfDocument,
                IsAboutDialogActive = actions.IsAboutDialogActive,
                IsDeleteDialogOpen = actions.IsDeleteDialogOpen,
                IsTextOptionsDialogOpen = actions.IsTextOptionsDialogOpen,
                IsToolbarCustomizationDialogOpen = actions.IsToolbarCustomizationDialogOpen,
                IsSearchOverlayOpen = actions.IsSearchOverlayOpen,
                CanSearchCurrentDocument = actions.CanSearchCurrentDocument
            };
        }
    }
}
