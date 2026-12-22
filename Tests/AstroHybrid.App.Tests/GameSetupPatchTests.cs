using System;
using System.IO;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class GameSetupPatchTests : IDisposable
    {
        // The worker command buffer table: 5 sizes in MiB, then the constants that follow them.
        private static readonly byte[] Table8 = Table(8);
        private static readonly byte[] Table16 = Table(16);

        private readonly string _root = Path.Combine(Path.GetTempPath(), "AstroHybrid-GameSetup-" + Path.GetRandomFileName());
        private readonly string _exe;

        public GameSetupPatchTests()
        {
            var runHybrid = Path.Combine(_root, "Build", "RunHybrid");
            Directory.CreateDirectory(runHybrid);
            _exe = Path.Combine(runHybrid, "AstroBot.exe");
        }

        [Fact]
        public void CommandBufferUpgradeChangesOnlyTheTableAndRunsOnce()
        {
            var data = new byte[128 * 1024];
            const int offset = 64 * 1024 + 3;
            Table8.CopyTo(data, offset);
            File.WriteAllBytes(_exe, data);

            Assert.True(new GameSetup(_root).UpgradeCommandBufferTable("AstroBot.exe"));
            Table16.CopyTo(data, offset);
            Assert.Equal(data, File.ReadAllBytes(_exe));

            using (File.Open(_exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.False(new GameSetup(_root).UpgradeCommandBufferTable("AstroBot.exe"));
        }

        [Fact]
        public void DuplicateSignaturesAreLeftUnpatched()
        {
            var data = new byte[128 * 1024];
            Table8.CopyTo(data, 10);
            Table8.CopyTo(data, data.Length - Table8.Length);
            File.WriteAllBytes(_exe, data);

            Assert.False(new GameSetup(_root).UpgradeCommandBufferTable("AstroBot.exe"));
            Assert.Equal(data, File.ReadAllBytes(_exe));
        }

        private static byte[] Table(int workerMib)
        {
            var words = new[] { workerMib, workerMib, workerMib, workerMib, workerMib, 0x00200010, 0x00400030, 8 };
            var bytes = new byte[words.Length * 4];
            Buffer.BlockCopy(words, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
    }
}
