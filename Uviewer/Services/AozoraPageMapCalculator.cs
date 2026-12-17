using Microsoft.Graphics.Canvas;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Uviewer.Models;

namespace Uviewer.Services
{
    public enum AozoraPageOrientation
    {
        Horizontal,
        Vertical
    }

    public sealed class AozoraPageMapCalculator
    {
        private readonly AozoraBlockMeasurer _measurer;

        public AozoraPageMapCalculator(AozoraBlockMeasurer measurer)
        {
            _measurer = measurer;
        }

        public Task<AozoraPageMapResult?> CalculateAsync(
            IReadOnlyList<AozoraBindingModel> blocks,
            AozoraBlockPaginationContext context,
            AozoraPageOrientation orientation,
            CancellationToken token)
        {
            return Task.Run<AozoraPageMapResult?>(() =>
            {
                bool twoColumns = orientation == AozoraPageOrientation.Horizontal && context.HorizontalColumnCount == 2;
                PrefixMeasurement[]? measurements = null;
                if (PaginationWork.ShouldParallelize(blocks.Count) && context.Device != null)
                {
                    if (!twoColumns) measurements = new PrefixMeasurement[blocks.Count];
                    PremeasureParagraphs(blocks, context, orientation, measurements, token);
                }

                if (twoColumns)
                {
                    var map = new Dictionary<int, int>(blocks.Count);
                    var list = blocks as List<AozoraBindingModel> ?? new List<AozoraBindingModel>(blocks);
                    var paginator = new AozoraBlockPaginator(_measurer);
                    int index = 0, page = 0;
                    while (index < list.Count)
                    {
                        token.ThrowIfCancellationRequested();
                        int start = index;
                        paginator.PaginateHorizontalPage(ref index, list, context);
                        if (index <= start) index = start + 1;
                        page++;
                        for (int i = start; i < index; i++) map[i] = page;
                    }
                    return new AozoraPageMapResult(map, Math.Max(1, page));
                }
                int pageCount = 1;
                float currentPageExtent = 0;
                var blockToPageMap = new Dictionary<int, int>(blocks.Count);
                var imageExistenceCache = new Dictionary<string, bool>(StringComparer.Ordinal);
                AozoraBindingModel? currentMergedBlock = null;
                int mergedStart = -1;
                int deferredFragments = 0;
                float currentMergedBlockExtent = 0;
                float pageLimit = GetPageLimit(context, orientation);

                bool ImageExists(string source)
                {
                    if (imageExistenceCache.TryGetValue(source, out bool exists))
                        return exists;

                    exists = context.ImageExists(source);
                    imageExistenceCache[source] = exists;
                    return exists;
                }

                for (int i = 0; i < blocks.Count; i++)
                {
                    if ((i & 127) == 0)
                        token.ThrowIfCancellationRequested();

                    var block = blocks[i];

                    if (currentPageExtent == 0 && block.IsBlankLine && !block.HasImage && !block.IsPageBreak)
                    {
                        blockToPageMap[i] = pageCount;
                        continue;
                    }

                    if (block.HasImage || block.IsPageBreak)
                    {
                        if (currentPageExtent > 0)
                        {
                            pageCount++;
                            currentPageExtent = 0;
                        }

                        blockToPageMap[i] = pageCount;

                        if (block.IsPageBreak)
                        {
                            if (i < blocks.Count - 1) pageCount++;
                            currentMergedBlock = null;
                            currentMergedBlockExtent = 0;
                            continue;
                        }

                        var aozoraImg = block.Inlines.OfType<AozoraImage>().FirstOrDefault();
                        if (aozoraImg != null && !ImageExists(aozoraImg.Source))
                        {
                            continue;
                        }

                        if (orientation == AozoraPageOrientation.Vertical &&
                            context.ImagePairingEnabled &&
                            aozoraImg != null &&
                            context.ShouldPairImage(aozoraImg.Source) &&
                            i < blocks.Count - 1)
                        {
                            i = MapPairedVerticalImagePage(
                                blocks,
                                i,
                                pageCount,
                                blockToPageMap,
                                context,
                                ImageExists);
                        }

                        if (i < blocks.Count - 1) pageCount++;
                        currentMergedBlock = null;
                        currentMergedBlockExtent = 0;
                        continue;
                    }

                    if (AozoraBlockPaginator.CanMerge(block, currentMergedBlock))
                    {
                        float fontSize = (float)(context.FontSize * currentMergedBlock!.FontSizeScale);
                        float newExtent;
                        var measured = measurements?[i] ?? default;
                        if (measured.FragmentCount == i - mergedStart + 1)
                        {
                            newExtent = measured.Extent;
                            deferredFragments++;
                        }
                        else
                        {
                            // Materialize skipped fragments only when the paragraph extends
                            // beyond the premeasured prefix or started on a new page.
                            if (ReferenceEquals(currentMergedBlock, blocks[mergedStart]))
                            {
                                currentMergedBlock = AozoraParserService.CloneBlockProperties(currentMergedBlock, true);
                                for (int j = mergedStart + 1; j <= mergedStart + deferredFragments; j++)
                                    currentMergedBlock.Inlines.AddRange(blocks[j].Inlines);
                            }
                            if (block.IsCodeBlock) currentMergedBlock.Inlines.Add(new AozoraLineBreak());
                            currentMergedBlock.Inlines.AddRange(block.Inlines);
                            newExtent = MeasureBlock(context, orientation, currentMergedBlock, fontSize);
                        }
                        float extentDiff = newExtent - currentMergedBlockExtent;
                        float tolerance = orientation == AozoraPageOrientation.Vertical
                            ? fontSize * 0.8f
                            : fontSize * 1.2f;

                        if (currentPageExtent + extentDiff > pageLimit + tolerance && currentPageExtent > 0)
                        {
                            pageCount++;
                            currentPageExtent = 0;
                        }
                        else
                        {
                            blockToPageMap[i] = pageCount;
                            currentPageExtent += extentDiff;
                            currentMergedBlockExtent = newExtent;
                            continue;
                        }
                    }

                    float fontSizeBase = (float)(context.FontSize * block.FontSizeScale);
                    float blockExtent = measurements?[i].FragmentCount == 1
                        ? measurements[i].Extent
                        : MeasureBlock(context, orientation, block, fontSizeBase);
                    blockExtent += GetKeigakomiAdjustment(block, currentMergedBlock, fontSizeBase, orientation);

                    float blockTolerance = orientation == AozoraPageOrientation.Vertical
                        ? fontSizeBase * 0.8f
                        : HorizontalHeadingLayout.BottomTolerance(block, fontSizeBase);

                    if (currentPageExtent > 0 && currentPageExtent + blockExtent > pageLimit + blockTolerance)
                    {
                        pageCount++;
                        currentPageExtent = 0;
                    }

                    blockToPageMap[i] = pageCount;
                    currentPageExtent += blockExtent;

                    if ((!block.IsTable || block.IsCodeBlock) && !block.IsPageBreak && block.HeadingLevel == 0)
                    {
                        mergedStart = i;
                        deferredFragments = 0;
                        currentMergedBlock = block;
                        currentMergedBlockExtent = blockExtent;
                    }
                    else
                    {
                        currentMergedBlock = null;
                    }

                }

                token.ThrowIfCancellationRequested();
                return new AozoraPageMapResult(blockToPageMap, pageCount);
            }, token);
        }

        private readonly record struct PrefixMeasurement(int FragmentCount, float Extent);

        private void PremeasureParagraphs(
            IReadOnlyList<AozoraBindingModel> blocks,
            AozoraBlockPaginationContext context,
            AozoraPageOrientation orientation,
            PrefixMeasurement[]? measurements,
            CancellationToken token)
        {
            // The parser splits ordinary paragraphs into short fragments. Both column
            // layouts measure successive prefixes until a page break changes the start.
            // Two-column pagination uses the shared cache. Single-column pagination
            // can read the extent directly when the fragment count still matches.
            const int maxFragments = 16;
            PaginationWork.ForRanges(blocks.Count, token, (start, end) =>
            {
                for (int i = start; i < end; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var first = blocks[i];
                    if (first.IsParagraphContinuation || first.IsPageBreak || first.IsTable ||
                        first.IsMarkdown || first.IsBlankLine || first.IsCodeBlock ||
                        first.HeadingLevel != 0 || first.Inlines is not [string]) continue;

                    float fontSize = (float)(context.FontSize * first.FontSizeScale);
                    float extent = MeasureBlock(context, orientation, first, fontSize);
                    if (measurements != null) measurements[i] = new(1, extent);
                    AozoraBindingModel? prefix = null;
                    // Bound speculative work for very long paragraphs. Only the worker
                    // owning the first fragment follows continuations across batch edges.
                    for (int j = i + 1; j < blocks.Count && j - i < maxFragments; j++)
                    {
                        var next = blocks[j];
                        if (extent >= GetPageLimit(context, orientation) ||
                            !AozoraBlockPaginator.CanMerge(next, first) || next.IsPageBreak ||
                            next.IsBlankLine || next.IsMarkdown || next.Inlines is not [string text]) break;

                        token.ThrowIfCancellationRequested();
                        prefix ??= AozoraParserService.CloneBlockProperties(first, true);
                        prefix.Inlines.Add(text);
                        extent = MeasureBlock(context, orientation, prefix, fontSize);
                        if (measurements != null) measurements[j] = new(j - i + 1, extent);
                    }
                }
            });
        }

        private int MapPairedVerticalImagePage(
            IReadOnlyList<AozoraBindingModel> blocks,
            int currentIndex,
            int pageCount,
            Dictionary<int, int> blockToPageMap,
            AozoraBlockPaginationContext context,
            Func<string, bool> imageExists)
        {
            int nextIndex = currentIndex + 1;
            while (nextIndex < blocks.Count)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                var nextBlock = blocks[nextIndex];
                if (nextBlock.HasImage)
                {
                    var nextImg = nextBlock.Inlines.OfType<AozoraImage>().FirstOrDefault();
                    if (nextImg != null && imageExists(nextImg.Source) && context.ShouldPairImage(nextImg.Source))
                    {
                        blockToPageMap[nextIndex] = pageCount;
                        return nextIndex;
                    }

                    break;
                }

                bool isWhitespace = nextBlock.Inlines.All(inline =>
                    inline is string s && string.IsNullOrWhiteSpace(s) || inline is AozoraLineBreak);

                if (!isWhitespace) break;

                blockToPageMap[nextIndex] = pageCount;
                nextIndex++;
            }

            return currentIndex;
        }

        private float MeasureBlock(
            AozoraBlockPaginationContext context,
            AozoraPageOrientation orientation,
            AozoraBindingModel block,
            float fontSize)
        {
            if (orientation == AozoraPageOrientation.Vertical)
            {
                return _measurer.MeasureVerticalBlockWidth(
                    context.Device,
                    block,
                    context.AvailableHeight,
                    fontSize,
                    context.DefaultFontFamily,
                    context.GetFontWeight);
            }

            return _measurer.MeasureHorizontalBlockHeight(
                context.Device,
                block,
                context.AvailableWidth,
                fontSize,
                context.DefaultFontFamily,
                context.GetFontWeight);
        }

        private static float GetPageLimit(AozoraBlockPaginationContext context, AozoraPageOrientation orientation)
        {
            return orientation == AozoraPageOrientation.Vertical
                ? context.AvailableWidth
                : context.AvailableHeight;
        }

        private static float GetKeigakomiAdjustment(
            AozoraBindingModel block,
            AozoraBindingModel? previousBlock,
            float fontSize,
            AozoraPageOrientation orientation)
        {
            if (orientation == AozoraPageOrientation.Vertical)
            {
                bool isKeigakomi = block.BorderColor != null || block.BorderThickness.Top > 0;
                bool wasKeigakomi = previousBlock != null && (previousBlock.BorderColor != null || previousBlock.BorderThickness.Top > 0);

                if (isKeigakomi && !wasKeigakomi) return 20f;
                if (!isKeigakomi && wasKeigakomi) return 20f;
                return 0f;
            }

            bool horizontalKeigakomi = block.BorderThickness.Top > 0 &&
                                       block.BorderThickness.Bottom > 0 &&
                                       block.BorderThickness.Left > 0 &&
                                       block.BorderThickness.Right > 0;
            bool previousHorizontalKeigakomi = previousBlock != null &&
                                               previousBlock.BorderThickness.Top > 0 &&
                                               previousBlock.BorderThickness.Bottom > 0 &&
                                               previousBlock.BorderThickness.Left > 0 &&
                                               previousBlock.BorderThickness.Right > 0;

            if (horizontalKeigakomi && !previousHorizontalKeigakomi) return 20f;
            if (!horizontalKeigakomi && previousHorizontalKeigakomi) return 20f + fontSize * 2.1f;
            return 0f;
        }
    }

    public sealed class AozoraPageMapResult
    {
        public AozoraPageMapResult(Dictionary<int, int> blockToPageMap, int totalPages)
        {
            BlockToPageMap = blockToPageMap;
            TotalPages = totalPages;
        }

        public Dictionary<int, int> BlockToPageMap { get; }
        public int TotalPages { get; }
    }
}
