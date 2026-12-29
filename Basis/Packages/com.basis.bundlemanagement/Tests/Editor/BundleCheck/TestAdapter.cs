namespace Basis.BundleCheck.Tests
{
    /// <summary>The tests of this folder are shared with a project on another test framework; this is all that differs.</summary>
    [System.AttributeUsage(System.AttributeTargets.Method)]
    public sealed class TestAttribute : NUnit.Framework.TestAttribute
    {
    }

    internal static class Expect
    {
        public static void True(bool condition, string message = null) => NUnit.Framework.Assert.IsTrue(condition, message);
        public static void Equal<T>(T expected, T actual, string message = null) => NUnit.Framework.Assert.IsTrue(System.Collections.Generic.EqualityComparer<T>.Default.Equals(expected, actual), $"{message}: expected {expected}, got {actual}");
        public static void Throws<T>(System.Action action) where T : System.Exception => NUnit.Framework.Assert.Throws<T>(() => action());
    }
}
