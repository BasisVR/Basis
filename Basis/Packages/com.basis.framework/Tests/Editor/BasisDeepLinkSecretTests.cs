using Basis.Scripts.Networking;
using NUnit.Framework;

namespace Basis.Tests
{
    public class BasisDeepLinkSecretTests
    {
        [TestCase("basisdemo://host.example:4296?password=s3cret", "basisdemo://host.example:4296?***")]
        [TestCase("--connection=host.example:4296#s3cret", "--connection=host.example:4296#***")]
        [TestCase("basisdemo://host.example:4296", "basisdemo://host.example:4296")]
        [TestCase("", "")]
        [TestCase(null, null)]
        public void LoggedLink_LeavesThePasswordOut(string link, string logged)
        {
            Assert.AreEqual(logged, BasisDeepLinkProvider.WithoutSecret(link));
        }
    }
}
