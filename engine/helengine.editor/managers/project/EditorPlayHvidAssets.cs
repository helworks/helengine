namespace helengine.editor {
    /// <summary>Stages seekable HVID files beside cooked content for the Windows reference player.</summary>
    internal static class EditorPlayHvidAssets {
        /// <summary>Mirrors only ordinary top-level video inputs from the project into its Play workspace.</summary>
        internal static void Stage(string projectRoot, string contentRoot) {
            string source = Path.GetFullPath(projectRoot);
            string output = Path.GetFullPath(contentRoot);
            foreach (string part in new[] { "assets", "videos", "ps1" }) {
                source = Path.Combine(source, part);
                output = Path.Combine(output, part);
                if (!Directory.Exists(source)) { return; }
                RejectLink(source);
                if (Directory.Exists(output)) { RejectLink(output); }
            }
            if (string.Equals(source, output, StringComparison.OrdinalIgnoreCase)) { return; }
            foreach (string path in Directory.EnumerateFiles(source)) {
                if (!string.Equals(Path.GetExtension(path), ".hvid", StringComparison.OrdinalIgnoreCase)) { continue; }
                RejectLink(path);
                Directory.CreateDirectory(output);
                string target = Path.Combine(output, Path.GetFileName(path));
                if (File.Exists(target)) { RejectLink(target); }
                File.Copy(path, target, true);
            }
        }

        /// <summary>Prevents project links from redirecting a Play copy outside the asset tree.</summary>
        static void RejectLink(string path) {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) {
                throw new InvalidDataException($"Linked HVID content is not supported: {path}");
            }
        }
    }
}
