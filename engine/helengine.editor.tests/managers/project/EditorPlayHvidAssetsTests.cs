namespace helengine.editor.tests.managers.project;

/// <summary>Verifies standalone video staging in the desktop Play workspace.</summary>
public sealed class EditorPlayHvidAssetsTests {
    /// <summary>Checks absent inputs, variants, metadata exclusion and replacement on the next Play.</summary>
    [Fact]
    public void Stage_PreservesVideoBytesAndAliases() {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string content = Path.Combine(root, "play");
        string folder = Path.Combine("assets", "videos", "ps1");
        string source = Path.Combine(root, folder);
        string output = Path.Combine(content, folder);
        EditorPlayHvidAssets.Stage(root, content);
        Assert.False(Directory.Exists(content));
        Directory.CreateDirectory(source);
        try {
            File.WriteAllText(Path.Combine(source, "INTRO.hvid"), "normal");
            File.WriteAllText(Path.Combine(source, "INTRO.low.hvid"), "variant");
            File.WriteAllText(Path.Combine(source, "INTRO.hvid.hmeta"), "metadata");
            EditorPlayHvidAssets.Stage(root, content);
            Assert.Equal(2, Directory.GetFiles(output).Length);
            Assert.Equal("variant", File.ReadAllText(Path.Combine(output, "INTRO.low.hvid")));
            File.WriteAllText(Path.Combine(source, "INTRO.hvid"), "replaced");
            EditorPlayHvidAssets.Stage(root, content);
            Assert.Equal("replaced", File.ReadAllText(Path.Combine(output, "INTRO.hvid")));
        } finally {
            Directory.Delete(root, true);
        }
    }
}
