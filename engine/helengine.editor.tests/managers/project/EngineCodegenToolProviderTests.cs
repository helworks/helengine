using System.ComponentModel;
using Xunit;

namespace helengine.editor.tests.managers.project {
    /// <summary>
    /// Verifies the engine codegen provider prefers the published tool, builds on demand keyed by submodule commit, and fails loudly.
    /// </summary>
    public sealed class EngineCodegenToolProviderTests : IDisposable {
        readonly string RootPath;
        readonly string EditorBaseDirectoryPath;
        readonly string SubmoduleRootPath;
        readonly string CacheRootPath;

        /// <summary>Creates an isolated source repository so cache regressions exercise the real Git input inventory.</summary>
        public EngineCodegenToolProviderTests() {
            RootPath = Path.Combine(Path.GetTempPath(), "helengine-codegen-provider-tests", Guid.NewGuid().ToString("N"));
            EditorBaseDirectoryPath = Path.Combine(RootPath, "editor");
            SubmoduleRootPath = Path.Combine(RootPath, "submodule");
            CacheRootPath = Path.Combine(RootPath, "cache");
            Directory.CreateDirectory(EditorBaseDirectoryPath);
            Directory.CreateDirectory(Path.Combine(SubmoduleRootPath, "codegen"));
            File.WriteAllText(Path.Combine(SubmoduleRootPath, "codegen", "codegen.csproj"), "<Project />");
            System.Diagnostics.ProcessStartInfo startInfo = new() {
                FileName = "git",
                UseShellExecute = false
            };
            startInfo.ArgumentList.Add("init");
            startInfo.ArgumentList.Add("--quiet");
            startInfo.ArgumentList.Add(SubmoduleRootPath);
            using System.Diagnostics.Process process = System.Diagnostics.Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not initialize the source fingerprint fixture repository.");
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }

        public void Dispose() {
            if (Directory.Exists(RootPath)) {
                Directory.Delete(RootPath, true);
            }
        }

        /// <summary>Published .NET apphosts require the platform's real executable name instead of a Windows-only extension.</summary>
        /// <param name="isWindows">Whether the selected host uses Windows executable naming.</param>
        /// <param name="expected">Executable basename produced by dotnet publish for that host.</param>
        [Theory]
        [InlineData(true, "codegen.exe")]
        [InlineData(false, "codegen")]
        public void ResolveToolFileName_UsesHostApphostName(bool isWindows, string expected) {
            Assert.Equal(expected, EngineCodegenToolProvider.ResolveToolFileName(isWindows));
        }

        /// <summary>
        /// Fake publisher that records calls and materialises the tool on publish.
        /// </summary>
        sealed class FakePublisher : IEngineCodegenToolPublisher {
            public string Commit = "abc123";
            public int PublishCallCount;
            public string LastOutputDirectoryPath = string.Empty;
            public bool ThrowOnReadCommit;

            /// <summary>Simulates a failed publish after an executable has been written.</summary>
            public bool ThrowOnPublish;

            public string ReadCommit(string submoduleRootPath) {
                if (ThrowOnReadCommit) {
                    throw new InvalidOperationException("git is unavailable");
                }
                return Commit;
            }

            /// <inheritdoc />
            public string ReadSourceFingerprint(string submoduleRootPath) {
                return new DotNetEngineCodegenToolPublisher().ReadSourceFingerprint(submoduleRootPath);
            }

            public void Publish(string codegenProjectPath, string outputDirectoryPath) {
                PublishCallCount++;
                LastOutputDirectoryPath = outputDirectoryPath;
                Directory.CreateDirectory(outputDirectoryPath);
                File.WriteAllText(Path.Combine(outputDirectoryPath, EngineCodegenToolProvider.ToolFileName), string.Empty);
                if (ThrowOnPublish) {
                    throw new InvalidOperationException("Publishing failed after writing the tool.");
                }
            }
        }

        [Fact]
        public void Resolve_WhenPublishedToolExists_ReturnsItWithoutPublishing() {
            string publishedDirectoryPath = Path.Combine(EditorBaseDirectoryPath, "codegen");
            Directory.CreateDirectory(publishedDirectoryPath);
            string publishedToolPath = Path.Combine(publishedDirectoryPath, EngineCodegenToolProvider.ToolFileName);
            File.WriteAllText(publishedToolPath, string.Empty);
            FakePublisher publisher = new();
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);

            string resolvedPath = provider.Resolve();

            Assert.Equal(publishedToolPath, resolvedPath);
            Assert.Equal(0, publisher.PublishCallCount);
        }

        [Fact]
        public void Resolve_WhenPublishedToolExists_DoesNotResolveSubmodule() {
            string publishedDirectoryPath = Path.Combine(EditorBaseDirectoryPath, "codegen");
            Directory.CreateDirectory(publishedDirectoryPath);
            string publishedToolPath = Path.Combine(publishedDirectoryPath, EngineCodegenToolProvider.ToolFileName);
            File.WriteAllText(publishedToolPath, string.Empty);
            FakePublisher publisher = new();
            EngineCodegenToolProvider provider = new(
                EditorBaseDirectoryPath,
                () => throw new InvalidOperationException("A packaged editor has no source tree to locate."),
                CacheRootPath,
                publisher);

            string resolvedPath = provider.Resolve();

            Assert.Equal(publishedToolPath, resolvedPath);
            Assert.Equal(0, publisher.PublishCallCount);
        }

        [Fact]
        public void Resolve_WhenNoPublishedToolAndSubmoduleResolverThrows_ThrowsNamingPublishedPath() {
            InvalidOperationException resolverFailure = new("No engine source root is reachable.");
            EngineCodegenToolProvider provider = new(
                EditorBaseDirectoryPath,
                () => throw resolverFailure,
                CacheRootPath,
                new FakePublisher());

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => provider.Resolve());

            Assert.Contains(Path.Combine(EditorBaseDirectoryPath, "codegen", EngineCodegenToolProvider.ToolFileName), exception.Message, StringComparison.Ordinal);
            Assert.Same(resolverFailure, exception.InnerException);
        }

        [Fact]
        public void Resolve_WhenNothingIsPublished_BuildsIntoCommitKeyedCacheDirectory() {
            FakePublisher publisher = new() { Commit = "deadbeef" };
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);

            string resolvedPath = provider.Resolve();

            string expectedDirectoryPath = Path.Combine(CacheRootPath, "codegen", "deadbeef");
            Assert.Equal(Path.Combine(expectedDirectoryPath, EngineCodegenToolProvider.ToolFileName), resolvedPath);
            Assert.Equal(expectedDirectoryPath, publisher.LastOutputDirectoryPath);
            Assert.Equal(1, publisher.PublishCallCount);
            Assert.True(File.Exists(resolvedPath));
        }

        [Fact]
        public void Resolve_WhenCachedBuildHasNoSourceStamp_RepublishesIt() {
            FakePublisher publisher = new() { Commit = "deadbeef" };
            string cachedDirectoryPath = Path.Combine(CacheRootPath, "codegen", "deadbeef");
            Directory.CreateDirectory(cachedDirectoryPath);
            File.WriteAllText(Path.Combine(cachedDirectoryPath, EngineCodegenToolProvider.ToolFileName), string.Empty);
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);

            string resolvedPath = provider.Resolve();

            Assert.Equal(Path.Combine(cachedDirectoryPath, EngineCodegenToolProvider.ToolFileName), resolvedPath);
            Assert.Equal(1, publisher.PublishCallCount);
        }

        /// <summary>Changes to source, build configuration and runtime templates invalidate a tool without changing its commit directory.</summary>
        /// <param name="relativePath">Build input whose content changes under the same commit.</param>
        [Theory]
        [InlineData("codegen/Program.cs")]
        [InlineData("codegen/codegen.csproj")]
        [InlineData("Directory.Build.props")]
        [InlineData("cs2.cpp/.net.cpp/runtime.hpp")]
        public void Resolve_WhenSourceChangesWithoutCommitChange_RepublishesInSameDirectory(string relativePath) {
            string inputPath = Path.Combine(SubmoduleRootPath, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(inputPath));
            File.WriteAllText(inputPath, "before");
            FakePublisher publisher = new();
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);
            string firstPath = provider.Resolve();
            File.WriteAllText(inputPath, "after");

            string secondPath = provider.Resolve();

            Assert.Equal(firstPath, secondPath);
            Assert.Equal(2, publisher.PublishCallCount);
        }

        /// <summary>Identical input bytes reuse the successful publication even when file timestamps change.</summary>
        [Fact]
        public void Resolve_WhenSourceContentIsUnchanged_ReusesPublishedTool() {
            string inputPath = Path.Combine(SubmoduleRootPath, "codegen", "Program.cs");
            File.WriteAllText(inputPath, "unchanged");
            FakePublisher publisher = new();
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);
            string firstPath = provider.Resolve();
            File.SetLastWriteTimeUtc(inputPath, DateTime.UtcNow.AddMinutes(1));

            string secondPath = provider.Resolve();

            Assert.Equal(firstPath, secondPath);
            Assert.Equal(1, publisher.PublishCallCount);
        }

        /// <summary>Ignored compiler outputs do not invalidate the source stamp or trigger repeated publishing.</summary>
        [Fact]
        public void Resolve_WhenIgnoredBuildArtifactsChange_ReusesPublishedTool() {
            File.WriteAllText(Path.Combine(SubmoduleRootPath, ".gitignore"), "bin/\nobj/\n");
            FakePublisher publisher = new();
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);
            string firstPath = provider.Resolve();
            string outputPath = Path.Combine(SubmoduleRootPath, "codegen", "obj");
            Directory.CreateDirectory(outputPath);
            File.WriteAllText(Path.Combine(outputPath, "Program.g.cs"), "generated compiler output");

            string secondPath = provider.Resolve();

            Assert.Equal(firstPath, secondPath);
            Assert.Equal(1, publisher.PublishCallCount);
        }

        /// <summary>A failed republish cannot reuse a partially overwritten executable, including after source reverts to its previously published content.</summary>
        [Fact]
        public void Resolve_WhenRepublishFails_DoesNotReuseOldExecutable() {
            string inputPath = Path.Combine(SubmoduleRootPath, "codegen", "Program.cs");
            File.WriteAllText(inputPath, "before");
            FakePublisher publisher = new();
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);
            string firstPath = provider.Resolve();
            File.WriteAllText(inputPath, "after");
            publisher.ThrowOnPublish = true;

            Assert.Throws<InvalidOperationException>(() => provider.Resolve());
            Assert.True(File.Exists(firstPath));
            File.WriteAllText(inputPath, "before");
            publisher.ThrowOnPublish = false;
            Assert.Equal(firstPath, provider.Resolve());
            Assert.Equal(3, publisher.PublishCallCount);
        }

        [Fact]
        public void Resolve_WhenCommitChanges_BuildsANewDirectory() {
            FakePublisher publisher = new() { Commit = "old000" };
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);
            provider.Resolve();
            publisher.Commit = "new111";

            string resolvedPath = provider.Resolve();

            Assert.Equal(Path.Combine(CacheRootPath, "codegen", "new111", EngineCodegenToolProvider.ToolFileName), resolvedPath);
            Assert.Equal(2, publisher.PublishCallCount);
        }

        [Fact]
        public void Resolve_WhenSubmoduleIsNotInitialised_ThrowsNamingSubmoduleAndCommand() {
            Directory.Delete(SubmoduleRootPath, true);
            FakePublisher publisher = new();
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => provider.Resolve());

            Assert.Contains(Path.Combine(EditorBaseDirectoryPath, "codegen", EngineCodegenToolProvider.ToolFileName), exception.Message, StringComparison.Ordinal);
            Assert.Contains(SubmoduleRootPath, exception.Message, StringComparison.Ordinal);
            Assert.Contains("git submodule update --init", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Resolve_WhenCommitCannotBeRead_ThrowsSayingGitIsRequired() {
            FakePublisher publisher = new() { ThrowOnReadCommit = true };
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => provider.Resolve());

            Assert.Contains("git", exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(Path.Combine(EditorBaseDirectoryPath, "codegen", EngineCodegenToolProvider.ToolFileName), exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Resolve_WhenPublishDoesNotProduceTool_Throws() {
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, new NoOutputPublisher());

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => provider.Resolve());

            Assert.Contains(Path.Combine(CacheRootPath, "codegen", "abc123", EngineCodegenToolProvider.ToolFileName), exception.Message, StringComparison.Ordinal);
        }

        sealed class NoOutputPublisher : IEngineCodegenToolPublisher {
            public string ReadCommit(string submoduleRootPath) {
                return "abc123";
            }

            /// <inheritdoc />
            public string ReadSourceFingerprint(string submoduleRootPath) {
                return new DotNetEngineCodegenToolPublisher().ReadSourceFingerprint(submoduleRootPath);
            }

            public void Publish(string codegenProjectPath, string outputDirectoryPath) {
                Directory.CreateDirectory(outputDirectoryPath);
            }
        }

        [Fact]
        public void Resolve_WhenPublishCannotRun_ThrowsNamingLocationsAndPreservesCause() {
            UnlaunchablePublisher publisher = new();
            EngineCodegenToolProvider provider = new(EditorBaseDirectoryPath, () => SubmoduleRootPath, CacheRootPath, publisher);

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => provider.Resolve());

            Assert.Contains(Path.Combine(EditorBaseDirectoryPath, "codegen", EngineCodegenToolProvider.ToolFileName), exception.Message, StringComparison.Ordinal);
            Assert.Contains(Path.Combine(SubmoduleRootPath, "codegen", "codegen.csproj"), exception.Message, StringComparison.Ordinal);
            Assert.Same(publisher.Thrown, exception.InnerException);
        }

        /// <summary>
        /// Fake publisher standing in for a missing dotnet on PATH, which surfaces as a Win32Exception from Process.Start.
        /// </summary>
        sealed class UnlaunchablePublisher : IEngineCodegenToolPublisher {
            public readonly Win32Exception Thrown = new("The system cannot find the file specified");

            public string ReadCommit(string submoduleRootPath) {
                return "abc123";
            }

            /// <inheritdoc />
            public string ReadSourceFingerprint(string submoduleRootPath) {
                return new DotNetEngineCodegenToolPublisher().ReadSourceFingerprint(submoduleRootPath);
            }

            public void Publish(string codegenProjectPath, string outputDirectoryPath) {
                throw Thrown;
            }
        }
    }
}
