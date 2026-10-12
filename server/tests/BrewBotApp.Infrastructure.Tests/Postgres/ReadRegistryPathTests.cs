using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadRegistryPathTests
{
    [Fact]
    public void Registry_directory_reparse_target_is_rejected()
    {
        var root = Path.Combine(Path.GetTempPath(), $"read-path-{Guid.NewGuid():N}");
        var expected = Path.Combine(root, ".artifacts", "persistent-get-databases");
        Directory.CreateDirectory(Path.GetDirectoryName(expected)!);
        var external = Path.Combine(Path.GetTempPath(), $"read-external-{Guid.NewGuid():N}");
        Directory.CreateDirectory(external);
        try
        {
            Assert.Throws<InvalidOperationException>(() =>
                ReadSettingsPublisher.ValidateRegistryDirectoryTarget(expected, root, true)
            );
            ReadSettingsPublisher.ValidateRegistryDirectoryTarget(expected, root, false);

            try
            {
                Directory.CreateSymbolicLink(expected, external);
                Assert.Throws<InvalidOperationException>(() =>
                    ReadSettingsPublisher.ValidateRegistryDirectory(expected, root)
                );
            }
            catch (IOException)
            {
                // The pure target-attribute branch above still verifies the guard on hosts
                // where creating a directory symlink requires privileges unavailable here.
            }
            catch (PlatformNotSupportedException)
            {
                // The pure target-attribute branch above still verifies the guard on hosts
                // without directory symlink support.
            }
        }
        finally
        {
            if (Directory.Exists(expected))
            {
                Directory.Delete(expected);
            }
            if (Directory.Exists(external))
            {
                Directory.Delete(external, recursive: true);
            }
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
