using System;
using System.Threading;
using System.Threading.Tasks;

namespace Uviewer.Services
{
    internal static class DocumentMemoryReclaimer
    {
        public static Task CollectAsync(bool reduceMemory = false, CancellationToken cancellationToken = default) => Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            // WinRT finalizers may need the UI dispatcher; never wait for them on it.
            GC.Collect();
            GC.WaitForPendingFinalizers();

            if (reduceMemory)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // A normal collection can leave gigabytes of empty committed regions
                // after decoding images. Return those regions only when entering tray idle.
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive,
                    blocking: true, compacting: true);
            }
        }, cancellationToken);
    }
}
