using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using helengine.editor.tests.managers.asset;

namespace helengine.editor.tests.managers.project;

/// <summary>Verifies byte-based engine reuse and refusal of incomplete or contaminated snapshots.</summary>
public sealed class EditorGeneratedCoreCacheTests : IDisposable {
    /// <summary>Isolated fixture directory under the test runner's configured temporary root.</summary>
    readonly string Root = Path.Combine(Path.GetTempPath(), "engine-cache", Guid.NewGuid().ToString("N"));
    /// <summary>Creates only fixture-owned directories and source files.</summary>
    public EditorGeneratedCoreCacheTests() {
        Directory.CreateDirectory(Path.Combine(Root, "source"));
        Directory.CreateDirectory(Path.Combine(Root, "output"));
        File.WriteAllText(Path.Combine(Root, "source", "Core.cs"), "source-a");
        File.WriteAllText(Path.Combine(Root, "tool"), "tool-a");
        File.WriteAllText(Path.Combine(Root, "output", "Core.cpp"), "generated-one");
    }
    /// <summary>Removes this fixture's private directory after releasing every cache lease.</summary>
    public void Dispose() => Directory.Delete(Root, true);
    /// <summary>Hashes the actual production inputs with a numeric-policy token.</summary>
    string Key(string policy = "float32") => EditorGeneratedCoreCacheFingerprint.Compute(
        new[] { Path.Combine(Root, "source") }, new[] { Path.Combine(Root, "tool") },
        new[] { policy }, CancellationToken.None);

    /// <summary>Builds the PS1 engine fingerprint for a fresh transport session over a persistent workspace.</summary>
    string Ps1Key(string session, string output, string option = "32") {
        List<string> tokens = new() { "--platform", "ps1", "--output", output };
        Dictionary<string, string> environment = new() {
            ["SSH_CONNECTION"] = session, ["SSH_CLIENT"] = session, ["SSH_TTY"] = session,
            ["INVOCATION_ID"] = session, ["SYSTEMD_EXEC_PID"] = session, ["JOURNAL_STREAM"] = session,
            ["HelengineRealArithmeticBits"] = option
        };
        EditorGeneratedCoreCacheInputs.AppendEnvironment(tokens, "ps1", environment);
        Assert.Equal("HelengineRealArithmeticBits", Assert.Single(environment).Key);
        return EditorGeneratedCoreCacheFingerprint.Compute(new[] { Path.Combine(Root, "source") },
            new[] { Path.Combine(Root, "tool") }, tokens, CancellationToken.None);
    }

    /// <summary>Changing the game constant and SSH launch restores only the engine from a verified snapshot.</summary>
    [Fact] public void Ps1_reuses_only_engine_between_CodeGain_edits() {
        string game = Path.Combine(Root, "HarnessSceneComponent.cs");
        string output = Path.Combine(Root, "output");
        File.WriteAllText(game, "const int CodeGain = 3;");
        string before = Ps1Key("first", output);
        using EditorGeneratedCoreCache cache = new(Path.Combine(Root, "cache"), CancellationToken.None);
        Assert.False(cache.TryRestore(before, output));
        Assert.Equal("snapshot-missing", cache.MissReason);
        cache.Store(before, output);
        File.WriteAllText(Path.Combine(output, "Harness.cpp"), "CodeGain = 3");
        File.WriteAllText(game, "const int CodeGain = 5;");
        Assert.True(cache.TryRestore(Ps1Key("second", output), output));
        Assert.Null(cache.MissReason);
        Assert.False(File.Exists(Path.Combine(output, "Harness.cpp")));
        Assert.Equal("const int CodeGain = 5;", File.ReadAllText(game));
        Assert.False(cache.TryRestore(Ps1Key("second", output, "64"), output));
        Assert.Equal("inputs-changed", cache.MissReason);
        Assert.NotEqual(before, Ps1Key("second", output + "-other"));
        File.WriteAllText(Path.Combine(Root, "source", "Core.cs"), "source-b");
        Assert.NotEqual(before, Ps1Key("second", output));
    }

    /// <summary>Unknown variables remain semantic and other targets retain their original launch environment.</summary>
    [Fact] public void Session_filter_is_narrow_and_PS1_specific() {
        Dictionary<string, string> environment = new() {
            ["SSH_CONNECTION"] = "session", ["SSH_CUSTOM"] = "feature", ["PS1_BUILD_JOBS"] = "2",
            ["CODEX_TOOL_CALL_ID"] = "call"
        };
        List<string> tokens = new();
        EditorGeneratedCoreCacheInputs.AppendEnvironment(tokens, "psp", environment);
        Assert.Equal(4, environment.Count);
        Assert.Contains("environment-value=session", tokens);
        tokens.Clear();
        EditorGeneratedCoreCacheInputs.AppendEnvironment(tokens, "ps1", environment);
        Assert.Equal("SSH_CUSTOM", Assert.Single(environment).Key);
        Assert.Contains("environment-value=feature", tokens);
        Assert.DoesNotContain("environment-value=session", tokens);
    }
    /// <summary>File timestamps do not invalidate unchanged bytes.</summary>
    [Fact] public void Touch_does_not_invalidate() {
        string before = Key();
        File.SetLastWriteTimeUtc(Path.Combine(Root, "source", "Core.cs"), DateTime.UtcNow.AddDays(1));
        Assert.Equal(before, Key());
    }

    /// <summary>Checks the independent serial v1 framing against the parallel scan, including absent paths and repeated inputs.</summary>
    [Fact] public void Parallel_inventory_preserves_serial_fingerprint() {
        string source = Path.Combine(Root, "source");
        string core = Path.Combine(source, "Core.cs");
        string tool = Path.Combine(Root, "tool");
        string unicode = Path.Combine(source, "ação & Ω.txt");
        string absent = Path.Combine(Root, "missing", "dependency");
        File.WriteAllBytes(unicode, new byte[131073]);
        List<string> frames = new() { "helengine-generated-core-cache-v1", "feature=α", "source-root", source };
        foreach (string path in new[] { core, unicode, absent, core, tool }) {
            frames.Add("file");
            frames.Add(path);
            frames.Add(File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant() : "missing");
        }
        string serialized = string.Concat(frames.Select(frame => JsonSerializer.Serialize(frame)));
        string expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serialized))).ToLowerInvariant();
        string[] files = [tool, absent, core, tool];
        string actual = EditorGeneratedCoreCacheFingerprint.Compute([source], files, ["feature=α"], CancellationToken.None);
        Assert.Equal(expected, actual);
        Directory.CreateDirectory(Path.GetDirectoryName(absent));
        File.WriteAllText(absent, "");
        Assert.NotEqual(expected, EditorGeneratedCoreCacheFingerprint.Compute([source], files, ["feature=α"], CancellationToken.None));
    }

    /// <summary>Cancelled discovery must never finish with the digest of a partial inventory.</summary>
    [Fact] public void Cancelled_inventory_does_not_return_a_key() {
        Assert.Throws<OperationCanceledException>(() => EditorGeneratedCoreCacheFingerprint.Compute(
            [], [Path.Combine(Root, "tool")], [], new CancellationToken(true)));
    }
    /// <summary>Same-size modifications invalidate even when the old timestamp is restored.</summary>
    [Fact] public void Source_bytes_invalidate_without_timestamp_change() {
        string file = Path.Combine(Root, "source", "Core.cs");
        string before = Key();
        DateTime stamp = File.GetLastWriteTimeUtc(file);
        File.WriteAllText(file, "source-b");
        File.SetLastWriteTimeUtc(file, stamp);
        Assert.NotEqual(before, Key());
    }
    /// <summary>New and removed source paths both invalidate the prior snapshot.</summary>
    [Fact] public void Source_inventory_changes_invalidate() {
        string before = Key();
        File.WriteAllText(Path.Combine(Root, "source", "New.cs"), "new");
        Assert.NotEqual(before, Key());
        File.Delete(Path.Combine(Root, "source", "New.cs"));
        Assert.Equal(before, Key());
        File.Delete(Path.Combine(Root, "source", "Core.cs"));
        Assert.NotEqual(before, Key());
    }
    /// <summary>Game scenes and intermediate outputs are not shared-engine source inputs.</summary>
    [Fact] public void Game_and_intermediate_output_changes_do_not_invalidate() {
        string before = Key();
        File.WriteAllText(Path.Combine(Root, "game.helen"), "new game scene");
        Directory.CreateDirectory(Path.Combine(Root, "source", "obj"));
        File.WriteAllText(Path.Combine(Root, "source", "obj", "Generated.cs"), "new output");
        Assert.Equal(before, Key());
    }
    /// <summary>Changing a tool or dependency file invalidates, as do changed compiler options.</summary>
    [Fact] public void Tool_dependency_and_numeric_policy_invalidate() {
        string before = Key();
        Assert.NotEqual(before, Key("float64"));
        File.WriteAllText(Path.Combine(Root, "tool"), "tool-b");
        Assert.NotEqual(before, Key());
    }
    /// <summary>Successful reuse restores exact bytes without retaining game augmentation.</summary>
    [Fact] public void Completed_snapshot_restores_without_game_contamination() {
        using EditorGeneratedCoreCache cache = new EditorGeneratedCoreCache(Path.Combine(Root, "cache"), CancellationToken.None);
        string restored = Path.Combine(Root, "restored");
        Assert.False(cache.TryRestore(Key(), restored));
        cache.Store(Key(), Path.Combine(Root, "output"));
        Assert.True(cache.TryRestore(Key(), restored));
        Assert.Equal("generated-one", File.ReadAllText(Path.Combine(restored, "Core.cpp")));
        File.WriteAllText(Path.Combine(restored, "Game.cpp"), "authored augmentation");
        Assert.True(cache.TryRestore(Key(), restored));
        Assert.False(File.Exists(Path.Combine(restored, "Game.cpp")));
        Assert.False(cache.TryRestore("different-inputs", restored));
    }
    /// <summary>Concurrent copies with repeated basenames must keep physical isolation from later game edits.</summary>
    [Fact] public void Nested_restore_removes_augmented_outputs_and_isolates_snapshot() {
        string output = Path.Combine(Root, "output");
        string restored = Path.Combine(Root, "restored");
        using EditorGeneratedCoreCache cache = new(Path.Combine(Root, "cache"), CancellationToken.None);
        for (int index = 0; index < 32; index++) {
            string folder = Path.Combine(output, "modules", index.ToString());
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Core.cpp"), "original-" + index);
        }
        cache.Store(Key(), output);
        Assert.True(cache.TryRestore(Key(), restored));
        File.WriteAllText(Path.Combine(restored, "modules", "1", "Core.cpp"), "augmented");
        Directory.CreateDirectory(Path.Combine(restored, "game"));
        File.WriteAllText(Path.Combine(restored, "game", "Core.cpp"), "stale-game");
        Assert.True(cache.TryRestore(Key(), restored));
        Assert.False(Directory.Exists(Path.Combine(restored, "game")));
        for (int index = 0; index < 32; index++) {
            Assert.Equal("original-" + index, File.ReadAllText(Path.Combine(restored, "modules", index.ToString(), "Core.cpp")));
        }
    }

    /// <summary>Cancellation while entering a lookup leaves the current output untouched.</summary>
    [Fact] public void Cancelled_restore_preserves_previous_output() {
        using CancellationTokenSource cancel = new();
        using EditorGeneratedCoreCache cache = new(Path.Combine(Root, "cache"), cancel.Token);
        string output = Path.Combine(Root, "output");
        cache.Store(Key(), output);
        string extra = Path.Combine(output, "Game.cpp");
        File.WriteAllText(extra, "previous");
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => cache.TryRestore(Key(), output));
        Assert.Equal("previous", File.ReadAllText(extra));
    }

    /// <summary>Never descend into a linked child during snapshot enumeration or destination cleanup.</summary>
    [DirectoryLinkFact] public void Linked_child_is_refused_before_deleting_the_destination() {
        using EditorGeneratedCoreCache cache = new(Path.Combine(Root, "cache"), CancellationToken.None);
        string output = Path.Combine(Root, "output");
        cache.Store(Key(), output);
        string outside = Path.Combine(Root, "source");
        string nested = Path.Combine(output, "module");
        Directory.CreateDirectory(nested);
        FileSystemInfo link = Directory.CreateSymbolicLink(Path.Combine(nested, "linked"), outside);
        try {
            Assert.Throws<InvalidDataException>(() => cache.TryRestore(Key(), output));
            Assert.Equal("source-a", File.ReadAllText(Path.Combine(outside, "Core.cs")));
            Assert.True(File.Exists(Path.Combine(output, "Core.cpp")));
        } finally {
            link.Delete();
        }
    }

    /// <summary>Corrupt, incomplete, extra and missing files force normal regeneration.</summary>
    [Theory]
    [InlineData("corrupt")][InlineData("missing")][InlineData("extra")][InlineData("manifest")][InlineData("unpublished")]
    public void Invalid_snapshot_is_a_miss(string failure) {
        using EditorGeneratedCoreCache cache = new EditorGeneratedCoreCache(Path.Combine(Root, "cache"), CancellationToken.None);
        cache.Store(Key(), Path.Combine(Root, "output"));
        string file = Path.Combine(Root, "cache", "tree", "Core.cpp");
        if (failure == "corrupt") { File.WriteAllText(file, "corrupted"); }
        else if (failure == "missing") { File.Delete(file); }
        else if (failure == "extra") { File.WriteAllText(Path.Combine(Root, "cache", "tree", "Extra.cpp"), "extra"); }
        else if (failure == "unpublished") { File.Move(Path.Combine(Root, "cache", "manifest.json"), Path.Combine(Root, "cache", "manifest.pending")); }
        else { File.WriteAllText(Path.Combine(Root, "cache", "manifest.json"), "{"); }
        Assert.False(cache.TryRestore(Key(), Path.Combine(Root, "restored")));
    }
    /// <summary>Snapshot storage cannot recursively overwrite itself or its source.</summary>
    [Fact] public void Overlapping_roots_are_rejected() {
        using EditorGeneratedCoreCache cache = new EditorGeneratedCoreCache(Path.Combine(Root, "cache"), CancellationToken.None);
        Assert.Throws<ArgumentException>(() => cache.Store(Key(), Path.Combine(Root, "cache", "tree")));
        Assert.Throws<ArgumentException>(() => cache.TryRestore(Key(), Root));
    }
    /// <summary>A second writer waits instead of reading or publishing a partial snapshot.</summary>
    [Fact] public void Concurrent_writer_wait_supports_cancellation() {
        using EditorGeneratedCoreCache first = new EditorGeneratedCoreCache(Path.Combine(Root, "cache"), CancellationToken.None);
        using CancellationTokenSource cancel = new CancellationTokenSource(150);
        Assert.Throws<OperationCanceledException>(() => {
            using EditorGeneratedCoreCache second = new EditorGeneratedCoreCache(Path.Combine(Root, "cache"), cancel.Token);
        });
    }
    /// <summary>Explicit imports and linked sources outside the engine root remain cache inputs.</summary>
    [Fact] public void External_import_and_linked_source_are_discovered() {
        string project = Path.Combine(Root, "source", "Core.csproj");
        File.WriteAllText(project, "<Project><Import Project='../shared.props'/><ItemGroup><Compile Include='../Linked.cs'/></ItemGroup></Project>");
        File.WriteAllText(Path.Combine(Root, "shared.props"), "<Project />");
        File.WriteAllText(Path.Combine(Root, "Linked.cs"), "source");
        HashSet<string> roots = new();
        HashSet<string> files = new();
        EditorGeneratedCoreCacheProjectInputs.Collect(project, roots, files);
        Assert.Contains(Path.Combine(Root, "shared.props"), files);
        Assert.Contains(Path.Combine(Root, "Linked.cs"), files);
    }
    /// <summary>Unknown dynamic paths disable optional caching instead of creating an incomplete identity.</summary>
    [Fact] public void Unresolved_dynamic_input_is_not_cacheable() {
        string project = Path.Combine(Root, "source", "Core.csproj");
        File.WriteAllText(project, "<Project><Import Project='$(UnknownExternalRoot)/shared.props'/></Project>");
        Assert.Throws<NotSupportedException>(() => EditorGeneratedCoreCacheProjectInputs.Collect(project, new(), new()));
    }
    /// <summary>Declared generated numeric source derives from the hashed target and options.</summary>
    [Fact] public void Declared_intermediate_generated_source_is_not_a_source_input() {
        string project = Path.Combine(Root, "source", "Core.csproj");
        File.WriteAllText(project, "<Project><PropertyGroup><Generated>$(IntermediateOutputPath)Numeric.g.cs</Generated></PropertyGroup><Target Name='Generate'><WriteLinesToFile File='$(Generated)'/><ItemGroup><Compile Include='$(Generated)'/></ItemGroup></Target></Project>");
        HashSet<string> files = new();
        EditorGeneratedCoreCacheProjectInputs.Collect(project, new(), files);
        Assert.Single(files);
        Assert.Contains(project, files);
    }
}
