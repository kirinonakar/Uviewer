using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Uviewer.Services
{
    // Owned by the dialog's UI thread. Only the loader performs background I/O and decoding.
    internal sealed class PageThumbnailCache<T> where T : class
    {
        private readonly int _count;
        private readonly int _capacity;
        private readonly Func<int, CancellationToken, Task<T?>> _load;
        private readonly Action<int, T> _display;
        private readonly Dictionary<int, T> _cache;
        private readonly Dictionary<int, CancellationTokenSource> _active = new();
        private readonly HashSet<int> _wanted = new();
        private readonly Queue<int> _pending = new();
        private int _first, _last;
        private bool _forward = true;

        internal PageThumbnailCache(int count, int capacity, Func<int, CancellationToken, Task<T?>> load,
            Action<int, T> display, Dictionary<int, T>? completed = null)
        {
            _count = count;
            _capacity = capacity;
            _load = load;
            _display = display;
            _cache = completed ?? new();
        }

        internal T? Get(int page) => _cache.GetValueOrDefault(page);

        // The document owns completed images. The dialog owns only outstanding work.
        internal void Stop()
        {
            _first = _last = 0;
            _wanted.Clear();
            _pending.Clear();
            foreach (var job in _active.Values.ToArray()) job.Cancel();
        }

        internal void SetViewport(int first, int last)
        {
            if (first == _first && last == _last) return;
            if (first != _first) _forward = first > _first;
            _first = first;
            _last = last;
            _pending.Clear();
            _wanted.Clear();

            // Rebuild priorities on a jump instead of draining stale work first.
            int limit = Math.Min(_count, Math.Max(_capacity, last - first + 1));
            void Request(int page)
            {
                if (page < 1 || page > _count || _wanted.Count >= limit) return;
                if (_wanted.Add(page) && !_cache.ContainsKey(page) && !_active.ContainsKey(page))
                    _pending.Enqueue(page);
            }

            for (int page = first; page <= last; page++) Request(page);
            int left = first, right = last;
            while (_wanted.Count < limit)
            {
                Request(_forward ? ++right : --left);
                Request(_forward ? ++right : --left);
                Request(_forward ? --left : ++right);
            }

            foreach (int page in _cache.Keys.ToArray())
                if (!_wanted.Contains(page)) _cache.Remove(page);
            foreach (var (page, job) in _active.ToArray())
                if (!_wanted.Contains(page)) job.Cancel();

            while (_active.Count < 2 && _pending.Count > 0) _ = RunWorkerAsync();
        }

        private async Task RunWorkerAsync()
        {
            while (_pending.TryDequeue(out int page))
            {
                using var job = new CancellationTokenSource();
                _active.Add(page, job);
                T? source = null;
                try
                {
                    await Task.Yield();
                    job.Token.ThrowIfCancellationRequested();
                    source = await _load(page, job.Token);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Page {page} thumbnail: {ex.Message}");
                }
                finally { _active.Remove(page); }

                if (!_wanted.Contains(page)) continue;
                if (job.IsCancellationRequested)
                {
                    // A quick reversal brought this page back before cancellation completed.
                    _pending.Enqueue(page);
                    continue;
                }
                if (source == null) continue;
                _cache[page] = source;
                _display(page, source);
            }
        }
    }
}
