using System;
using System.Collections.Generic;
using System.Linq;
using Uviewer.Models;

namespace Uviewer.Services
{
    public sealed class TextResumeService
    {
        public int GetSavedStartLine(
            IEnumerable<RecentItem> recentItems,
            IEnumerable<FavoriteItem> favorites,
            string name,
            string? path,
            bool isWebDav = false,
            string? server = null)
        {
            if (isWebDav && string.IsNullOrEmpty(server)) return 1;

            bool Matches(bool remote, string? serverName, string itemName, string itemPath) =>
                isWebDav == remote &&
                (!remote || string.Equals(serverName, server, StringComparison.Ordinal)) &&
                string.Equals(path == null ? itemName : itemPath, path ?? name,
                    remote ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

            try
            {
                var recent = recentItems.OrderByDescending(r => r.AccessedAt)
                    .FirstOrDefault(r => Matches(r.IsWebDav, r.WebDavServerName, r.Name, r.Path));

                if (recent != null)
                {
                    if (recent.SavedLine > 1) return recent.SavedLine;
                    if (recent.SavedPage > 0) return -recent.SavedPage;
                    return 1;
                }

                var favorite = favorites.FirstOrDefault(f => Matches(f.IsWebDav, f.WebDavServerName, f.Name, f.Path));
                if (favorite != null)
                {
                    if (favorite.SavedLine > 1) return favorite.SavedLine;
                    if (favorite.SavedPage > 0) return -favorite.SavedPage;
                }
            }
            catch
            {
            }

            return 1;
        }
    }
}
