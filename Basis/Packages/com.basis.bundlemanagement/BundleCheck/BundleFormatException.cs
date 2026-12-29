using System;

namespace Basis.BundleCheck
{
    /// <summary>The bundle holds something that cannot be read safely.</summary>
    public sealed class BundleFormatException : Exception
    {
        /// <summary>The bundle may be whole, but checking it would take too long.</summary>
        public bool IsTooMuchWork { get; internal set; }

        public BundleFormatException(string message) : base(message)
        {
        }
    }
}
