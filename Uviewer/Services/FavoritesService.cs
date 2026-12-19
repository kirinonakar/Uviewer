using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Uviewer.Models;

namespace Uviewer.Services
{
    public enum FavoriteSaveResult
    {
        Unchanged,
        Added,
        Updated,
        PositionUpdated
    }

    public class FavoritesService
    {
        private readonly ObservableCollection<FavoriteItem> _favorites = new();
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly string _path;

        public ReadOnlyObservableCollection<FavoriteItem> Favorites { get; }
        public event EventHandler? FavoritesUpdated;

        public FavoritesService() : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Uviewer", "favorites.json"))
        {
        }

        internal FavoritesService(string path)
        {
            _path = path;
            Favorites = new ReadOnlyObservableCollection<FavoriteItem>(_favorites);
        }

        public Task LoadFavoritesAsync() => ApplyAsync(null);

        // Every edit is committed immediately. Never write a stale window snapshot at shutdown.
        public async Task WaitForPendingWritesAsync()
        {
            await _gate.WaitAsync();
            _gate.Release();
        }

        private async Task<FavoriteSaveResult> ApplyAsync(Func<List<FavoriteItem>, FavoriteSaveResult>? edit)
        {
            await _gate.WaitAsync();
            try
            {
                var (items, result) = await Task.Run(() => ReadAndCommit(edit));
                _favorites.Clear();
                foreach (var item in items)
                    _favorites.Add(item);

                if (result != FavoriteSaveResult.Unchanged)
                    FavoritesUpdated?.Invoke(this, EventArgs.Empty);
                return result;
            }
            finally
            {
                _gate.Release();
            }
        }

        private (List<FavoriteItem>, FavoriteSaveResult) ReadAndCommit(
            Func<List<FavoriteItem>, FavoriteSaveResult>? edit)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            // Lock a separate file because replacing the JSON changes its file handle.
            using var fileLock = RetryFileAccess(() =>
                File.Open(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
            var items = RetryFileAccess(ReadLatest);
            var result = edit?.Invoke(items) ?? FavoriteSaveResult.Unchanged;
            if (result != FavoriteSaveResult.Unchanged)
                WriteAtomically(items, keepPrevious: true);
            return (items, result);
        }

        private static T RetryFileAccess<T>(Func<T> operation)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    return operation();
                }
                // Windows may report access denied while a file is pending deletion.
                catch (UnauthorizedAccessException) when (attempt < 8)
                {
                    Thread.Sleep(25);
                }
                catch (IOException ex) when ((ex.HResult & 0xffff) == 32 && attempt < 100)
                {
                    Thread.Sleep(25);
                }
            }
        }

        private List<FavoriteItem> ReadLatest()
        {
            try
            {
                return ReadItems(_path);
            }
            catch (FileNotFoundException)
            {
                if (!File.Exists(_path + ".bak"))
                    return new();
            }
            catch (JsonException) when (File.Exists(_path + ".bak"))
            {
                // Restore only a validated backup. Never rotate corrupt JSON into it.
            }

            var backup = ReadItems(_path + ".bak");
            WriteAtomically(backup, keepPrevious: false);
            return backup;
        }

        private static List<FavoriteItem> ReadItems(string path)
        {
            using var stream = File.OpenRead(path);
            var items = JsonSerializer.Deserialize(stream, FavoritesContext.Default.ListFavoriteItem);
            if (items == null || items.Any(item => item == null || string.IsNullOrEmpty(item.Path)))
                throw new JsonException($"Invalid favorites file: {path}");
            return items;
        }

        private void WriteAtomically(List<FavoriteItem> items, bool keepPrevious)
        {
            string temp = _path + ".tmp";
            try
            {
                using (var stream = File.Create(temp))
                {
                    JsonSerializer.Serialize(stream, items, FavoritesContext.Default.ListFavoriteItem);
                    stream.Flush(flushToDisk: true);
                }

                if (keepPrevious)
                {
                    // Seed the first backup from the new data, then retain the last valid version.
                    var source = File.Exists(_path) ? _path : temp;
                    File.Copy(source, _path + ".bak.tmp", overwrite: true);
                    MoveIntoPlace(_path + ".bak.tmp", _path + ".bak");
                }
                MoveIntoPlace(temp, _path);
            }
            finally
            {
                File.Delete(temp);
                File.Delete(_path + ".bak.tmp");
            }
        }

        private static void MoveIntoPlace(string source, string destination)
        {
            RetryFileAccess(() =>
            {
                File.Move(source, destination, overwrite: true);
                return true;
            });
        }

        private static FavoriteItem? Find(List<FavoriteItem> items, FavoriteItem favorite)
        {
            string path = favorite.Path.Replace('\\', '/').TrimEnd('/');
            return items.FirstOrDefault(f =>
                f.Path.Replace('\\', '/').TrimEnd('/').Equals(path, favorite.IsWebDav ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) &&
                f.Type == favorite.Type && f.IsWebDav == favorite.IsWebDav &&
                string.Equals(f.WebDavServerName, favorite.WebDavServerName, StringComparison.Ordinal));
        }

        public Task<FavoriteSaveResult> AddOrUpdateFavoriteAsync(FavoriteItem favorite, bool isManualSave)
        {
            return ApplyAsync(items =>
            {
                var existing = Find(items, favorite);
                if (existing == null)
                {
                    items.Add(favorite);
                    return FavoriteSaveResult.Added;
                }
                if (!isManualSave)
                    return FavoriteSaveResult.Unchanged;

                bool positionChanged = HasPositionChanged(existing, favorite);
                favorite.IsPinned = existing.IsPinned;
                if (!positionChanged)
                    favorite.CreatedAt = existing.CreatedAt;
                items[items.IndexOf(existing)] = favorite;
                return positionChanged ? FavoriteSaveResult.PositionUpdated : FavoriteSaveResult.Updated;
            });
        }

        private static bool HasPositionChanged(FavoriteItem existing, FavoriteItem favorite)
        {
            return !string.Equals(existing.ArchiveEntryKey, favorite.ArchiveEntryKey, StringComparison.Ordinal) ||
                   !NullableDoubleEquals(existing.ScrollOffset, favorite.ScrollOffset) ||
                   existing.SavedPage != favorite.SavedPage ||
                   existing.ChapterIndex != favorite.ChapterIndex ||
                   existing.SavedLine != favorite.SavedLine ||
                   existing.SavedBlockIndex != favorite.SavedBlockIndex ||
                   existing.IsVertical != favorite.IsVertical ||
                   !DoubleEquals(existing.Progress, favorite.Progress);
        }

        private static bool NullableDoubleEquals(double? left, double? right)
        {
            if (!left.HasValue || !right.HasValue)
            {
                return left.HasValue == right.HasValue;
            }

            return DoubleEquals(left.Value, right.Value);
        }

        private static bool DoubleEquals(double left, double right)
        {
            return Math.Abs(left - right) < 0.001;
        }

        public Task RemoveFavoriteAsync(FavoriteItem favorite)
        {
            return ApplyAsync(items =>
            {
                var existing = Find(items, favorite);
                if (existing == null)
                    return FavoriteSaveResult.Unchanged;
                items.Remove(existing);
                return FavoriteSaveResult.Updated;
            });
        }

        public Task TogglePinAsync(FavoriteItem favorite)
        {
            return ApplyAsync(items =>
            {
                var existing = Find(items, favorite);
                if (existing == null)
                    return FavoriteSaveResult.Unchanged;
                existing.IsPinned = !existing.IsPinned;
                return FavoriteSaveResult.Updated;
            });
        }
    }
}
