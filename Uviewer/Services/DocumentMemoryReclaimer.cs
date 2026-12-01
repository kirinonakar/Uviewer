using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Uviewer.Services
{
    internal static class DocumentMemoryReclaimer
    {
        // Leave headroom below 100 MB for dispatcher and tray menu activity.
        private const int TrayWorkingSetThreshold = 96_000_000;
        private const int HeapOptimizeResources = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessMemoryCountersEx2
        {
            public uint Size, PageFaultCount;
            public nuint PeakWorkingSetSize, WorkingSetSize;
            public nuint QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage;
            public nuint QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage;
            public nuint PagefileUsage, PeakPagefileUsage, PrivateUsage, PrivateWorkingSetSize;
            public ulong SharedCommitUsage;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool K32GetProcessMemoryInfo(IntPtr process, ref ProcessMemoryCountersEx2 counters, uint size);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool K32EmptyWorkingSet(IntPtr process);

        public static void TrimTrayWorkingSetIfNeeded(bool enteringTray = false)
        {
            var process = GetCurrentProcess();
            var counters = new ProcessMemoryCountersEx2 { Size = (uint)Marshal.SizeOf<ProcessMemoryCountersEx2>() };
            bool hasCounters = K32GetProcessMemoryInfo(process, ref counters, counters.Size);
            if (!hasCounters)
            {
                counters.Size = (uint)Marshal.OffsetOf<ProcessMemoryCountersEx2>(nameof(ProcessMemoryCountersEx2.PrivateUsage));
                hasCounters = K32GetProcessMemoryInfo(process, ref counters, counters.Size);
            }
            if (hasCounters)
            {
                // Older Windows builds only fill the original working-set fields.
                nuint resident = counters.PrivateWorkingSetSize != 0 ? counters.PrivateWorkingSetSize : counters.WorkingSetSize;
                if (resident < TrayWorkingSetThreshold) return;
            }
            else if (!enteringTray)
            {
                return;
            }

            if (!K32EmptyWorkingSet(process))
                System.Diagnostics.Debug.WriteLine($"Tray working-set trim failed: {Marshal.GetLastWin32Error()}");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HeapOptimizeResourcesInformation
        {
            public uint Version;
            public uint Flags;
        }

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool HeapSetInformation(IntPtr heap, int informationClass,
            ref HeapOptimizeResourcesInformation information, nuint length);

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

                cancellationToken.ThrowIfCancellationRequested();
                // Let Windows decommit unused native heap blocks after WinRT finalization.
                var options = new HeapOptimizeResourcesInformation { Version = 1 };
                if (!HeapSetInformation(IntPtr.Zero, HeapOptimizeResources, ref options,
                    (nuint)Marshal.SizeOf<HeapOptimizeResourcesInformation>()))
                {
                    System.Diagnostics.Debug.WriteLine($"Native heap optimization failed: {Marshal.GetLastWin32Error()}");
                }
            }
        }, cancellationToken);
    }
}
