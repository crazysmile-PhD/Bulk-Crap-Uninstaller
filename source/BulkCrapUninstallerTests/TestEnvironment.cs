using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class TestEnvironment
{
    [AssemblyInitialize]
    public static void Initialize(TestContext context) => CleanupFixture.Initialize();

    [AssemblyCleanup]
    public static void Restore() => CleanupFixture.Restore();
}
