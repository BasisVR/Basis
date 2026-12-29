using System;
using System.Threading;

namespace Basis.BundleCheck
{
    /// <summary>
    /// How much work one bundle may cause in all. The limits count work, not time, so a bundle gets the same answer on every
    /// device.
    /// </summary>
    internal sealed class BundleWork
    {
        // A 500 MB world with 130,000 objects takes 0.3 million steps and reads 14 MB. The upper limits hold for any size, so that
        // no bundle keeps the check busy for long.
        private const long FreeBytes = 1L << 30, FreeSteps = 10_000_000, MostBytes = 8L << 30, MostSteps = 100_000_000;
        private const int MaxFields = 1_000_000, MaxFiles = 100_000, MaxReferences = 200_000;

        private readonly CancellationToken cancellation;
        private long bytes = FreeBytes, steps = FreeSteps, allowedBytes = FreeBytes, allowedSteps = FreeSteps;
        private int fields = MaxFields, files = MaxFiles, references = MaxReferences;

        public BundleWork(CancellationToken cancellation = default)
        {
            this.cancellation = cancellation;
        }

        public static BundleFormatException TooMuch() => new BundleFormatException("the bundle asks for too much work") { IsTooMuchWork = true };

        /// <summary>The largest part used of what this bundle may read and walk, from 0 to 1.</summary>
        public double Used => Math.Min(1, Math.Max(1 - (double)bytes / allowedBytes, 1 - (double)steps / allowedSteps));

        /// <summary>A file of objects may cause work in proportion to its size and to the number of its objects.</summary>
        public void Allow(long size, int objects)
        {
            long moreBytes = Math.Min(size * 8 + objects * 4096L, MostBytes - allowedBytes), moreSteps = Math.Min(size * 2 + objects * 64L, MostSteps - allowedSteps);
            allowedBytes += moreBytes;
            bytes += moreBytes;
            allowedSteps += moreSteps;
            steps += moreSteps;
            references += (int)Math.Min(size / 32, 100_000_000);
        }

        public void SpendBytes(long count)
        {
            cancellation.ThrowIfCancellationRequested();
            if (count > 0 && (bytes -= count) < 0)
            {
                throw TooMuch();
            }
        }

        public void SpendStep()
        {
            if (--steps < 0)
            {
                throw TooMuch();
            }
            if ((steps & 0xFFFFF) == 0)
            {
                cancellation.ThrowIfCancellationRequested();
            }
        }

        public void SpendField()
        {
            if (--fields < 0)
            {
                throw TooMuch();
            }
        }

        public void SpendFiles(int count)
        {
            if ((files -= count) < 0)
            {
                throw TooMuch();
            }
        }

        public void SpendReferences(int count)
        {
            if ((references -= count) < 0)
            {
                throw TooMuch();
            }
        }
    }
}
