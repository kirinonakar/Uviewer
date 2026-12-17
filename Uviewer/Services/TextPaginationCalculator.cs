using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Uviewer.Models;

namespace Uviewer.Services
{
    public static class TextPaginationCalculator
    {
        /// <summary>
        /// Calculates pagination for a list of TextLine objects using Win2D for text measurement.
        /// Performs calculation in a background task to prevent UI blocking.
        /// </summary>
        public static async Task<PaginationResult?> CalculatePagesAsync(
            List<TextLine> linesToCalc,
            double viewportWidth,
            double viewportHeight,
            float fontSize,
            string fontFamily,
            CancellationToken token)
        {
            if (linesToCalc == null || linesToCalc.Count == 0) return null;

            return await Task.Run(() =>
            {
                int count = linesToCalc.Count;
                int[] pages = new int[count];
                double totalH = 0;
                double currentPageHeight = 0;
                int currentPage = 1;

                // LineHeight 일관성 유지: Math.Ceiling(line.FontSize * 1.8)
                double lineHeight = Math.Ceiling(fontSize * 1.8);

                // Win2D 기반 정밀 측정을 위해 리소스 생성 (백그라운드 스레드에서 활용 가능)
                var device = CanvasDevice.GetSharedDevice();
                // Store wrapped line counts in the output buffer until the ordered pass.
                PaginationWork.ForRanges(count, token, (start, end) =>
                {
                    CanvasTextFormat? format = null;
                    try
                    {
                        for (int i = start; i < end; i++)
                        {
                            token.ThrowIfCancellationRequested();
                            var line = linesToCalc[i];
                            if (line == null) continue;
                            string text = line.Content;
                            double maxWidth = line.MaxWidth > 0 ? line.MaxWidth : viewportWidth;
                            pages[i] = 1;
                            if (text.Length == 0 ||
                                (text.Length * (fontSize * 0.5) <= maxWidth &&
                                 (text.Length * fontSize <= maxWidth || !ContainsCJK(text))))
                                continue;

                            format ??= new CanvasTextFormat
                            {
                                FontSize = fontSize,
                                FontFamily = fontFamily,
                                WordWrapping = CanvasWordWrapping.Wrap
                            };
                            try
                            {
                                using var layout = new CanvasTextLayout(device, text, format, (float)maxWidth, 0);
                                pages[i] = layout.LineCount;
                            }
                            catch { /* Keep the single-line fallback. */ }
                        }
                    }
                    finally
                    {
                        format?.Dispose();
                    }
                });

                for (int i = 0; i < count; i++)
                {
                    if ((i & 127) == 0) token.ThrowIfCancellationRequested();
                    if (linesToCalc[i] == null) continue;
                    double lineH = pages[i] * lineHeight;
                    if (currentPageHeight > 0 && currentPageHeight + lineH > viewportHeight)
                    {
                        currentPage++;
                        currentPageHeight = 0;
                    }

                    pages[i] = currentPage;
                    currentPageHeight += lineH;
                    totalH += lineH;
                }

                return new PaginationResult
                {
                    Pages = pages,
                    TotalPages = currentPage,
                    TotalHeight = totalH
                };
            }, token);
        }

        /// <summary>
        /// Detects if the string contains CJK characters.
        /// </summary>
        public static bool ContainsCJK(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text)
            {
                if (c >= 0x2E80 && c <= 0x9FFF) return true; // Han
                if (c >= 0xAC00 && c <= 0xD7AF) return true; // Hangul
                if (c >= 0x3040 && c <= 0x30FF) return true; // Kana
            }
            return false;
        }
    }
}
