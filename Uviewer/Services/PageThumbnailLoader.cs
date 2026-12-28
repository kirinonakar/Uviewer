using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Uviewer.Models;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace Uviewer.Services
{
    internal static class PageThumbnailLoader
    {
        internal const int Size = 192;

        internal static async Task<ImageSource?> LoadAsync(ImageEntry entry, ArchiveSession archive,
            WebDavService webDav, CancellationToken token)
        {
            string? path = entry.FilePath;
            if (!entry.IsArchiveEntry && entry.WebDavPath != null && !File.Exists(path))
                path = await webDav.DownloadToTempFileAsync(entry.WebDavPath, token);

            var png = await Task.Run(async () =>
            {
                // Archive entries share the container path. Decode the selected member only.
                if (entry.ArchiveEntryKey is { } key)
                {
                    var bytes = await archive.ReadEntryBytesAsync(key, token);
                    if (bytes == null) return null;
                    using var member = new MemoryStream(bytes, writable: false);
                    return await ArchiveThumbnailEncoder.EncodeAsync(member, Size, token);
                }
                if (path == null) return null;
                using var file = File.OpenRead(path);
                return await ArchiveThumbnailEncoder.EncodeAsync(file, Size, token);
            }, token);
            if (png == null) return null;
            token.ThrowIfCancellationRequested();
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(png.AsBuffer()).AsTask(token);
            return await DecodeAsync(stream, token);
        }

        internal static async Task<ImageSource> DecodeAsync(InMemoryRandomAccessStream stream, CancellationToken token)
        {
            stream.Seek(0);
            var image = new BitmapImage();
            await image.SetSourceAsync(stream).AsTask(token);
            return image;
        }
    }

    public sealed partial class PdfDocumentSession
    {
        internal async Task<ImageSource?> LoadThumbnailAsync(int position, CancellationToken token)
        {
            uint index = (uint)(position - 1);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, DocumentToken);
            token = linked.Token;
            token.ThrowIfCancellationRequested();
            using var page = Document?.GetPage(index);
            var pdfium = _pdfiumDocument;
            if (page == null && pdfium == null) return null;
            var size = pdfium?.GetPageSize(index);
            double width = size?.Width ?? page!.Size.Width;
            double height = size?.Height ?? page!.Size.Height;
            double scale = PageThumbnailLoader.Size / Math.Max(width, height);
            uint w = (uint)Math.Max(1, Math.Round(width * scale));
            uint h = (uint)Math.Max(1, Math.Round(height * scale));
            if (pdfium != null)
            {
                var pixels = await Task.Run(() => pdfium.Render(index, w, h, token), token);
                token.ThrowIfCancellationRequested();
                var bitmap = new WriteableBitmap((int)w, (int)h);
                using var buffer = bitmap.PixelBuffer.AsStream();
                buffer.Write(pixels);
                bitmap.Invalidate();
                return bitmap;
            }

            using var stream = new InMemoryRandomAccessStream();
            var options = new PdfPageRenderOptions { DestinationWidth = w, DestinationHeight = h };
            await page!.RenderToStreamAsync(stream, options).AsTask(token);
            return await PageThumbnailLoader.DecodeAsync(stream, token);
        }
    }
}
