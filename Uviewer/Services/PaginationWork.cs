using System;
using System.Threading;
using System.Threading.Tasks;

namespace Uviewer.Services;

internal static class PaginationWork
{
    public static bool ShouldParallelize(int count) => count >= 1024 && Environment.ProcessorCount > 2;

    public static void ForRanges(int count, CancellationToken token, Action<int, int> measure)
    {
        // Keep small documents serial and leave CPU capacity for rendering.
        int workers = Math.Clamp(Environment.ProcessorCount - 1, 1, 4);
        if (!ShouldParallelize(count))
        {
            measure(0, count);
            return;
        }

        const int batchSize = 256;
        var options = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = workers };
        Parallel.For(0, (count - 1) / batchSize + 1, options, batch =>
        {
            int start = batch * batchSize;
            measure(start, start + Math.Min(batchSize, count - start));
        });
    }
}
