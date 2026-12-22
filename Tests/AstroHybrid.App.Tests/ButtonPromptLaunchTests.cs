using System;
using System.Collections.Generic;
using System.IO;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class ButtonPromptLaunchTests : IDisposable
    {
        private static readonly IReadOnlyDictionary<int, string> UsLayout = new Dictionary<int, string>();
        private readonly string _root = Path.Combine(Path.GetTempPath(), "AstroHybrid-Gombképek-" + Guid.NewGuid().ToString("N"));
        private readonly string _runHybrid;

        public ButtonPromptLaunchTests()
        {
            _runHybrid = Path.Combine(_root, "Build", "RunHybrid");
            Directory.CreateDirectory(_runHybrid);
        }

        [Fact]
        public void PicturesTableAndLabels() => ButtonPromptTests.Check();

        [Fact]
        public void TheTableReachesTheGameAndDoesNotPrepareTheShadersAgain()
        {
            Directory.CreateDirectory(Path.Combine(_runHybrid, "PipelineLists"));
            File.WriteAllText(ShaderPrep.ListPath(_runHybrid), "list");
            File.WriteAllText(Path.Combine(_runHybrid, "AstroBot.exe"), "game");
            ZArchiveFixture.Write(Path.Combine(_runHybrid, "app0.zar"), ButtonPromptTests.GameFiles(), compressed: true);
            var launcher = new LauncherService(_root);
            var environment = launcher.BuildEnvironmentVariables(new AppSettings(), null, null);
            ShaderPrep.MarkDone(_runHybrid, environment);

            launcher.AddButtonPrompts(environment, new AppSettings(), UsLayout);
            Assert.Equal("prompts.bin", environment["ASTROHYBRID_PROMPTS"]);
            Assert.True(File.Exists(Path.Combine(_runHybrid, "prompts.bin")));
            Assert.False(ShaderPrep.Needed(_runHybrid, environment));
        }

        [Fact]
        public void TheGameStartsWithoutATableWhenItsFilesAreMissing()
        {
            var launcher = new LauncherService(_root);
            var environment = launcher.BuildEnvironmentVariables(new AppSettings(), null, null);
            launcher.AddButtonPrompts(environment, new AppSettings(), UsLayout);
            Assert.False(environment.ContainsKey("ASTROHYBRID_PROMPTS"));
        }

        [Fact]
        public void LooseFilesAreFoundThroughAnAlias()
        {
            var data = Path.Combine(_root, "dump", "data");
            Directory.CreateDirectory(Path.Combine(data, "prein", "ui", "gfx"));
            Assert.Null(PromptFiles.Find(_runHybrid));
            File.WriteAllText(Path.Combine(_runHybrid, GameSetup.App0AliasesFile), "/app0/data=" + data);
            Assert.NotNull(PromptFiles.Find(_runHybrid));
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
