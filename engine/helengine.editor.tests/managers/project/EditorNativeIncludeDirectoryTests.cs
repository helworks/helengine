namespace helengine.editor.tests.managers.project;

/// <summary>Verifies the build graph publishes only its source project's optional native include directory.</summary>
public sealed class EditorNativeIncludeDirectoryTests {
    /// <summary>Projects without native headers keep an empty contract; an existing native directory becomes one absolute compile input.</summary>
    [Fact]
    public void ResolveProjectNativeIncludes_UsesOnlyTheExistingSourceNativeDirectory() {
        string root = OperatingSystem.IsMacOS()
            ? "/tmp/helengine/gevo/macos/tests/native-include-discovery"
            : Path.Combine(AppContext.BaseDirectory, "tests", "native-include-discovery");
        if (Directory.Exists(root)) { Directory.Delete(root, true); }
        Directory.CreateDirectory(root);
        Assert.Empty(EditorPlatformBuildGraphRunner.ResolveProjectNativeIncludeDirectories(root));
        string native = Path.Combine(root, "native");
        Directory.CreateDirectory(native);
        Assert.Equal(new[] { Path.GetFullPath(native) }, EditorPlatformBuildGraphRunner.ResolveProjectNativeIncludeDirectories(root));
    }
}
