using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Uviewer.Models;

namespace Uviewer.Services;

public class RecentService
{
    private const int MaxRecentItems = 10;
    private readonly ObservableCollection<RecentItem> _recentItems = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonFileStore<List<RecentItem>> _store;
    public ReadOnlyObservableCollection<RecentItem> RecentItems { get; }
    public event EventHandler? RecentItemsUpdated;

    public RecentService() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Uviewer", "recent.json")) { }

    internal RecentService(string path)
    {
        RecentItems = new(_recentItems);
        _store = new(path, RecentContext.Default.ListRecentItem,
            items => items.All(i => i != null && !string.IsNullOrEmpty(i.Path) && !string.IsNullOrEmpty(i.Type)));
    }

    public Task LoadRecentItemsAsync() => ApplyAsync(null);

    public async Task WaitForPendingWritesAsync()
    {
        await _gate.WaitAsync();
        _gate.Release();
    }

    private async Task ApplyAsync(Action<List<RecentItem>>? edit)
    {
        await _gate.WaitAsync();
        try
        {
            var latest = await Task.Run(() => edit == null ? _store.Read() ?? new() :
                _store.Update(current =>
                {
                    current ??= new();
                    edit(current);
                    return current;
                }));

            _recentItems.Clear();
            foreach (var item in latest) _recentItems.Add(item);
            if (edit != null) RecentItemsUpdated?.Invoke(this, EventArgs.Empty);
        }
        finally { _gate.Release(); }
    }

    public Task AddToRecentAsync(RecentItem item, bool saveCurrentPosition = true) =>
        ApplyAsync(items =>
        {
            var previous = items.FirstOrDefault(r => Matches(r, item.Path, item.Type, item.IsWebDav, item.WebDavServerName));
            items.RemoveAll(r => Matches(r, item.Path, item.Type, item.IsWebDav, item.WebDavServerName));
            // Opening a document only changes recency. Another window may have saved a newer position.
            if (!saveCurrentPosition && previous != null)
            {
                previous.AccessedAt = item.AccessedAt;
                previous.Name = item.Name;
                item = previous;
            }
            items.Insert(0, item);
            if (items.Count > MaxRecentItems)
                items.RemoveRange(MaxRecentItems, items.Count - MaxRecentItems);
        });

    public Task RemoveRecentAsync(RecentItem item) =>
        ApplyAsync(items => items.RemoveAll(r => Matches(r, item.Path, item.Type, item.IsWebDav, item.WebDavServerName)));

    public RecentItem? FindExisting(string path, string type, bool isWebDav, string? server) =>
        _recentItems.FirstOrDefault(r => Matches(r, path, type, isWebDav, server));

    private static bool Matches(RecentItem r, string path, string type, bool isWebDav, string? server) =>
        r.IsWebDav == isWebDav &&
        (!isWebDav || string.Equals(r.WebDavServerName, server, StringComparison.Ordinal)) &&
        string.Equals(r.Path, path, isWebDav ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) &&
        string.Equals(r.Type, type, StringComparison.OrdinalIgnoreCase);
}
