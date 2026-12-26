using NUnit.Framework;

namespace AcManager.Tools.Tests {
    /// <summary>What the app does on start (LinuxBootstrap) and the tests rely on: code pages for zip names.</summary>
    [SetUpFixture]
    public class LinuxSetup {
        [OneTimeSetUp]
        public void Setup() {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        }
    }
}
