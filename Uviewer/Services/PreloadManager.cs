using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Dispatching;
using Uviewer.Models;
using Uviewer.Services;

namespace Uviewer.Services
{
    public class PreloadManager : IDisposable
    {
        private readonly ImageCacheManager _imageCache;
        private readonly DispatcherQueue _dispatcherQueue;
        internal const int ImagePreloadCount = 5;
        private const int DirectionalImagePreloadCount = 8;
        private const int MaxConcurrentImagePreloads = 3;
        private const int PdfCacheKeepRange = 20;

        private CancellationTokenSource? _preloadCts;
        private ImagePreloadRequest? _imageRequest;
        private Task? _imagePreloadTask;
        private Dictionary<ImageEntry, Task> _activeImagePreloads = new();
        private PdfPreloadRequest? _pdfRequest;
        private Task? _pdfPreloadTask;

        private sealed record ImagePreloadRequest(
            int CurrentIndex, List<ImageEntry> Entries, double Zoom, int Generation,
            CanvasBitmap? CurrentBitmap, CanvasBitmap? LeftBitmap, CanvasBitmap? RightBitmap,
            Func<ImageEntry, CancellationToken, Task<CanvasBitmap?>> Load,
            Action Invalidate, bool PrioritizeNext, bool RequireSharpening);

        private sealed record PdfPreloadRequest(
            int CurrentIndex, List<ImageEntry> Entries, double Zoom, int Generation,
            CanvasBitmap? CurrentBitmap, CanvasBitmap? LeftBitmap, CanvasBitmap? RightBitmap,
            Func<ImageEntry, CancellationToken, Task<CanvasBitmap?>> Load,
            Action Invalidate, bool PrioritizeNext);

        public PreloadManager(ImageCacheManager imageCache, DispatcherQueue dispatcherQueue)
        {
            _imageCache = imageCache ?? throw new ArgumentNullException(nameof(imageCache));
            _dispatcherQueue = dispatcherQueue ?? throw new ArgumentNullException(nameof(dispatcherQueue));
        }

        // 기존 프리로드 작업 취소
        public void CancelAll()
        {
            _imageRequest = null;
            _activeImagePreloads = new();
            _pdfRequest = null;
            _pdfPreloadTask = null;
            _preloadCts?.Cancel();
            _preloadCts?.Dispose();
            _preloadCts = null;
        }

        // Next/Prev 방향을 통합한 프리로드 시작 메서드
        public async Task StartPreloadAsync(
            int currentIndex,
            List<ImageEntry> entries,
            bool isPdfMode,
            double zoomLevel,
            CanvasBitmap? currentBitmap,
            CanvasBitmap? leftBitmap,
            CanvasBitmap? rightBitmap,
            Func<ImageEntry, CancellationToken, Task<CanvasBitmap?>> loadBitmapFunc,
            Action invalidateCanvasAction,
            bool prioritizeNext = true,
            bool requireSharpening = false)
        {
            try
            {
                if (isPdfMode)
                {
                    await StartPdfPreloadAsync(new PdfPreloadRequest(
                        currentIndex, entries, zoomLevel, _imageCache.Generation,
                        currentBitmap, leftBitmap, rightBitmap, loadBitmapFunc,
                        invalidateCanvasAction, prioritizeNext));
                    return;
                }

                await StartImagePreloadAsync(new ImagePreloadRequest(
                    currentIndex, entries, zoomLevel, _imageCache.Generation,
                    currentBitmap, leftBitmap, rightBitmap, loadBitmapFunc,
                    invalidateCanvasAction, prioritizeNext, requireSharpening));
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Preload error: {ex.Message}");
            }
        }

        internal Task WaitForImagePreloadAsync(ImageEntry entry, CancellationToken token)
        {
            if (_imageRequest?.Generation == _imageCache.Generation &&
                _activeImagePreloads.TryGetValue(entry, out var load))
            {
                return load.WaitAsync(token);
            }

            return Task.CompletedTask;
        }

        private Task StartImagePreloadAsync(ImagePreloadRequest request)
        {
            var previousTask = _imagePreloadTask;
            if (_imageRequest == null ||
                !ReferenceEquals(_imageRequest.Entries, request.Entries) ||
                _imageRequest.Generation != request.Generation ||
                _imageRequest.RequireSharpening != request.RequireSharpening)
            {
                CancelAll();
                _preloadCts = new CancellationTokenSource();
                // The replacement worker awaits the old decodes before taking new slots.
                _imagePreloadTask = null;
            }

            // Keep useful work in flight while the desired window moves.
            _imageRequest = request;
            return _imagePreloadTask is { IsCompleted: false }
                ? _imagePreloadTask
                : _imagePreloadTask = RunImagePreloadAsync(_preloadCts!.Token, previousTask);
        }

        private async Task RunImagePreloadAsync(CancellationToken token, Task? previousTask)
        {
            // Each document owns its pending tasks, including while a canceled decode finishes.
            var active = _activeImagePreloads;
            await Task.Yield();
            if (previousTask is { IsCompleted: false }) await previousTask;

            var attempted = new HashSet<int>();
            ImagePreloadRequest? previousRequest = null;
            while (!token.IsCancellationRequested &&
                _imageRequest is { } request && request.Generation == _imageCache.Generation)
            {
                if (!ReferenceEquals(request, previousRequest))
                {
                    attempted.Clear();
                    previousRequest = request;
                    int keepCount = ImagePreloadCount * 2;
                    int firstIndex = FileExplorerService.GetNextImageIndex(request.Entries, request.CurrentIndex, keepCount, false);
                    int lastIndex = FileExplorerService.GetNextImageIndex(request.Entries, request.CurrentIndex, keepCount, true);
                    _imageCache.CleanupOldPreloadedImages(
                        firstIndex, lastIndex, request.CurrentBitmap, request.LeftBitmap, request.RightBitmap);
                }

                while (active.Count < MaxConcurrentImagePreloads)
                {
                    int index = FindImagePreloadIndex(request, attempted);
                    if (index < 0) break;
                    var entry = request.Entries[index];
                    // Capture the canvas and options on the UI thread. Archive I/O
                    // and native decoding already run asynchronously.
                    active.Add(entry, LoadImagePreviewAsync(request, entry, index, token));
                }

                if (active.Count == 0) return;
                await Task.WhenAny(active.Values);
                foreach (var entry in active.Where(pair => pair.Value.IsCompleted).Select(pair => pair.Key).ToArray())
                    active.Remove(entry);
            }
            await Task.WhenAll(active.Values);
            active.Clear();
        }

        private int FindImagePreloadIndex(ImagePreloadRequest request, HashSet<int> attempted)
        {
            foreach (bool forward in new[] { request.PrioritizeNext, !request.PrioritizeNext })
            {
                int index = request.CurrentIndex;
                int count = forward == request.PrioritizeNext ? DirectionalImagePreloadCount : ImagePreloadCount;
                for (int distance = 0; distance < count; distance++)
                {
                    int next = FileExplorerService.GetNextImageIndex(request.Entries, index, 1, forward);
                    if (next == index) break;
                    index = next;

                    if (attempted.Add(index) &&
                        !_activeImagePreloads.ContainsKey(request.Entries[index]) &&
                        !_imageCache.ShouldSkipPreload(index, false, request.Zoom, request.RequireSharpening) &&
                        _imageCache.TryMarkForLoading(index, request.Generation))
                    {
                        return index;
                    }
                }
            }

            return -1;
        }

        private async Task LoadImagePreviewAsync(
            ImagePreloadRequest request, ImageEntry entry, int index, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var bitmap = await request.Load(entry, token);
                if (bitmap != null && _imageCache.UpdateCache(index, bitmap, false, request.Zoom,
                    request.CurrentBitmap, request.Generation, token, preserveExisting: true))
                {
                    _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                    {
                        if (!token.IsCancellationRequested && request.Generation == _imageCache.Generation)
                            request.Invalidate();
                    });
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Image preload error: {ex.Message}");
            }
            finally
            {
                _imageCache.UnmarkLoading(index, request.Generation);
            }
        }

        private Task StartPdfPreloadAsync(PdfPreloadRequest request)
        {
            var previousTask = _pdfPreloadTask;
            // Navigation updates the desired window without cancelling useful
            // in-flight pages. Document/cache/zoom changes still cancel the scope.
            if (_pdfRequest == null ||
                !ReferenceEquals(_pdfRequest.Entries, request.Entries) ||
                _pdfRequest.Generation != request.Generation ||
                _pdfRequest.Zoom != request.Zoom)
            {
                CancelAll();
                _preloadCts = new CancellationTokenSource();
            }

            _pdfRequest = request;
            if (_pdfPreloadTask == null || _pdfPreloadTask.IsCompleted)
                _pdfPreloadTask = RunPdfPreloadAsync(_preloadCts!.Token, previousTask);
            return _pdfPreloadTask;
        }

        private async Task RunPdfPreloadAsync(CancellationToken token, Task? previousTask)
        {
            // Capture UI-owned canvas/context on the caller's dispatcher, not
            // inside Task.Run. Native rendering itself is asynchronous.
            await Task.Yield();
            // A replaced zoom scope must release its loading marks before the
            // new scope selects pages, otherwise the nearest pages can be skipped.
            if (previousTask != null)
            {
                try { await previousTask; }
                catch (OperationCanceledException) { }
            }
            var attempted = new HashSet<int>();
            PdfPreloadRequest? previousRequest = null;
            while (!token.IsCancellationRequested)
            {
                var request = _pdfRequest;
                if (request == null || request.Generation != _imageCache.Generation) return;
                if (!ReferenceEquals(previousRequest, request)) attempted.Clear();
                previousRequest = request;

                var batch = new List<Task>(2);
                // Zooming out exposes more than three pages on either side.
                int previewRange = Math.Clamp((int)Math.Ceiling(2 / request.Zoom) + 1, 3, 20);
                for (int distance = 1; distance <= previewRange && batch.Count < 2; distance++)
                {
                    int direction = request.PrioritizeNext ? 1 : -1;
                    foreach (int index in new[] {
                        request.CurrentIndex + distance * direction,
                        request.CurrentIndex - distance * direction })
                    {
                        if (batch.Count == 2) break;
                        if (index < 0 || index >= request.Entries.Count ||
                            !request.Entries[index].IsPdfEntry ||
                            _imageCache.GetPreloadedImage(index) != null ||
                            !attempted.Add(index)) continue;
                        batch.Add(LoadPdfPreviewAsync(request, index, token));
                    }
                }

                if (batch.Count == 0)
                {
                    _imageCache.CleanupOldPreloadedImages(request.CurrentIndex - PdfCacheKeepRange,
                        request.CurrentIndex + PdfCacheKeepRange, request.CurrentBitmap, request.LeftBitmap, request.RightBitmap);
                    return;
                }

                // Only two pages are queued at a time. After each batch, read the
                // newest navigation direction instead of rendering a stale queue.
                await Task.WhenAll(batch);
            }
        }

        private async Task LoadPdfPreviewAsync(PdfPreloadRequest request, int index, CancellationToken token)
        {
            if (!_imageCache.TryMarkForLoading(index, request.Generation)) return;
            try
            {
                token.ThrowIfCancellationRequested();
                var bitmap = await request.Load(request.Entries[index], token);
                if (bitmap == null) return;
                if (_imageCache.UpdateCache(index, bitmap, true, request.Zoom,
                    _pdfRequest?.CurrentBitmap, request.Generation, token, preserveExisting: true))
                {
                    if (!token.IsCancellationRequested) request.Invalidate();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"PDF preload error: {ex.Message}");
            }
            finally
            {
                _imageCache.UnmarkLoading(index, request.Generation);
            }
        }

        public void Dispose()
        {
            CancelAll();
        }
    }
}
