using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls.Primitives;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Uviewer.Models;

namespace Uviewer.Services
{
    public sealed class ExplorerController
    {
        private readonly ExplorerState _state;
        private readonly IThumbnailService _thumbnailService;
        private readonly DispatcherQueue _dispatcher;
        private const int DescendantSearchDelayMs = 250;
        private CancellationTokenSource? _descendantSearchCts;
        private readonly Dictionary<SelectorItem, FileItem> _thumbnailContainers = new();
        private bool _thumbnailRefreshQueued;
        private bool _thumbnailsSuspended;
        private int _folderLoadVersion;
        private bool _isFolderLoading;

        public int ThumbnailDecodePixelWidth { get; set; } = 200;
        public bool ShowFolderThumbnails { get; set; }
        public IReadOnlyList<FileItem> AllItems => _state.AllItems;
        public IReadOnlyList<FileItem> VisibleItems => _state.Items;
        public bool IsFilterActive => _state.IsFilterActive;
        public bool HasNoFilterResults => _state.HasNoFilterResults;
        public event EventHandler? ItemsChanged
        {
            add => _state.ItemsChanged += value;
            remove => _state.ItemsChanged -= value;
        }

        /// <summary>
        /// WebDAV처럼 원격 폴더를 하위까지 검색할 때 사용하는 검색 소스. 로컬 모드에서는 null입니다.
        /// </summary>
        public IExplorerRemoteSearchSource? RemoteSearchSource { get; set; }

        public void SetFilter(string text, ExplorerFilterKind kind)
        {
            _state.SetFilter(text, kind);
            RestartDescendantSearch();
        }

        /// <summary>현재 필터로 하위 폴더 검색을 다시 시작합니다(폴더를 이동한 뒤 호출).</summary>
        public void RefreshFilterSearch() => RestartDescendantSearch();

        /// <summary>진행 중인 하위 폴더 검색을 중단합니다.</summary>
        public void CancelFilterSearch()
        {
            _descendantSearchCts?.Cancel();
            _descendantSearchCts = null;
        }

        internal void SuspendForTray()
        {
            _thumbnailsSuspended = true;
            CancelFilterSearch();
            _state.CancelThumbnailLoading();
            _thumbnailService.ClearMemoryCache();
            _state.ClearThumbnails(includeFiles: true);
        }

        internal void ResumeFromTray()
        {
            if (!_thumbnailsSuspended) return;

            _thumbnailsSuspended = false;
            StartThumbnailLoading();
        }

        public ExplorerController(
            ExplorerState state,
            IThumbnailService thumbnailService,
            DispatcherQueue dispatcher)
        {
            _state = state;
            _thumbnailService = thumbnailService;
            _dispatcher = dispatcher;
        }

        public void LoadFolder(
            string path,
            Action<string> onPathChanged,
            Action<Exception> onLoadError,
            Action? onItemsLoaded = null)
        {
            int loadVersion = ++_folderLoadVersion;
            _isFolderLoading = true;
            _state.CurrentPath = path;
            onPathChanged(path);
            _ = LoadFolderCoreAsync(path, loadVersion, onLoadError, onItemsLoaded);
        }

        public void SetSortMode(ExplorerSortMode sortMode)
        {
            _state.SortMode = sortMode;
        }

        public void SetViewMode(bool isGrid)
        {
            _state.IsGridView = isGrid;
            if (isGrid) StartThumbnailLoading();
            else _state.CancelThumbnailLoading();
        }

        private async Task LoadFolderCoreAsync(
            string path,
            int loadVersion,
            Action<Exception> onLoadError,
            Action? onItemsLoaded)
        {
            try
            {
                var newItems = await FileExplorerService
                    .GetFolderContentsAsync(path, _state.SortMode)
                    .ConfigureAwait(false);

                _dispatcher.TryEnqueue(() =>
                {
                    if (loadVersion != _folderLoadVersion) return;

                    _isFolderLoading = false;
                    if (_state.CurrentPath != path) return;

                    _state.ReplaceItems(newItems);
                    onItemsLoaded?.Invoke();
                    if (_state.IsFilterActive) RestartDescendantSearch();
                    StartThumbnailLoading();
                });
            }
            catch (Exception ex)
            {
                _dispatcher.TryEnqueue(() =>
                {
                    if (loadVersion != _folderLoadVersion) return;

                    _isFolderLoading = false;
                    if (_state.CurrentPath != path) return;

                    onLoadError(ex);
                    StartThumbnailLoading();
                });
            }
        }

        /// <summary>
        /// 필터가 활성화되면 현재 폴더의 하위 폴더까지 검색해 결과를 반영합니다.
        /// 타이핑 중 불필요한 탐색을 줄이기 위해 잠시 기다린 뒤 시작하고, 이전 탐색은 취소합니다.
        /// </summary>
        private void RestartDescendantSearch()
        {
            CancelFilterSearch();
            if (_thumbnailsSuspended || !_state.IsFilterActive) return;

            var filterText = _state.FilterText;
            var kind = _state.FilterKind;
            var generation = _state.ItemsGeneration;

            var remoteSource = RemoteSearchSource;
            if (remoteSource is { CanSearch: true })
            {
                var remoteCts = new CancellationTokenSource();
                _descendantSearchCts = remoteCts;
                _ = SearchRemoteDescendantItemsAsync(remoteSource, filterText, kind, generation, remoteCts);
                return;
            }

            var rootPath = _state.CurrentPath;
            if (string.IsNullOrEmpty(rootPath) || rootPath == FileExplorerService.LocalRootPath || !Directory.Exists(rootPath)) return;

            var cts = new CancellationTokenSource();
            _descendantSearchCts = cts;

            _ = SearchDescendantItemsAsync(rootPath, filterText, kind, generation, cts);
        }

        private async Task SearchDescendantItemsAsync(
            string rootPath,
            string filterText,
            ExplorerFilterKind kind,
            int generation,
            CancellationTokenSource cts)
        {
            var token = cts.Token;
            try
            {
                await Task.Delay(DescendantSearchDelayMs, token).ConfigureAwait(false);

                var items = await FileExplorerService
                    .GetDescendantContentsAsync(rootPath, filterText, kind, _state.SortMode, token)
                    .ConfigureAwait(false);

                _dispatcher.TryEnqueue(() =>
                {
                    if (token.IsCancellationRequested) return;

                    _state.ApplyDescendantItems(items, filterText, kind, generation);
                    if (items.Count > 0) StartThumbnailLoading();
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Descendant filter search failed: {ex.Message}");
            }
        }

        /// <summary>
        /// 원격(WebDAV) 폴더를 병렬로 탐색합니다. 결과는 찾는 즉시 배치로 도착해 순서대로 목록에 추가됩니다.
        /// </summary>
        private async Task SearchRemoteDescendantItemsAsync(
            IExplorerRemoteSearchSource source,
            string filterText,
            ExplorerFilterKind kind,
            int generation,
            CancellationTokenSource cts)
        {
            var token = cts.Token;
            try
            {
                await Task.Delay(DescendantSearchDelayMs, token).ConfigureAwait(false);

                await source.SearchAsync(filterText, kind, items =>
                {
                    if (token.IsCancellationRequested) return;

                    _dispatcher.TryEnqueue(() =>
                    {
                        if (token.IsCancellationRequested) return;

                        _state.AppendDescendantItems(items, filterText, kind, generation);
                    });
                }, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Remote descendant filter search failed: {ex.Message}");
            }
        }

        internal void UpdateThumbnailContainer(SelectorItem container, FileItem? item)
        {
            if (_thumbnailContainers.TryGetValue(container, out var previous))
            {
                if (ReferenceEquals(previous, item)) return;
                _thumbnailContainers.Remove(container);
                _state.CancelThumbnailLoading();
                previous.Thumbnail = null;
            }

            if (item != null) _thumbnailContainers[container] = item;
            StartThumbnailLoading();
        }

        private void StartThumbnailLoading()
        {
            if (!_state.IsGridView || _thumbnailsSuspended || _isFolderLoading || _thumbnailRefreshQueued) return;

            // A layout pass can recycle and prepare many tiles before the dispatcher yields.
            _thumbnailRefreshQueued = _dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                _thumbnailRefreshQueued = false;
                if (!_state.IsGridView || _thumbnailsSuspended || _isFolderLoading || _thumbnailContainers.Count == 0) return;

                _ = _thumbnailService.LoadThumbnailsAsync(_thumbnailContainers.Values.Distinct().ToArray(),
                    _dispatcher, _state.RestartThumbnailLoading(), ThumbnailDecodePixelWidth, ShowFolderThumbnails);
            });
        }

        public void RefreshThumbnails(bool clearExisting)
        {
            _state.CancelThumbnailLoading();
            _state.ClearThumbnails(includeFiles: clearExisting);
            StartThumbnailLoading();
        }
    }
}
