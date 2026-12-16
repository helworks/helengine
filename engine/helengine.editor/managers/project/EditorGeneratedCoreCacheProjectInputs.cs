using System.Xml.Linq;

namespace helengine.editor {
    /// <summary>Finds explicit imports and linked source inputs; unresolvable dynamic inputs disable optional reuse.</summary>
    internal static class EditorGeneratedCoreCacheProjectInputs {
        /// <summary>Collects a project's source/import closure without executing arbitrary build targets.</summary>
        internal static void Collect(string project, HashSet<string> roots, HashSet<string> files) {
            string full = Path.GetFullPath(project);
            Visit(full, Path.GetDirectoryName(full), roots, files, new(StringComparer.Ordinal), new(StringComparer.Ordinal));
        }

        /// <summary>Evaluates an implicit configuration file relative to the project that imports it.</summary>
        internal static void CollectConfiguration(string path, string projectDirectory, HashSet<string> roots, HashSet<string> files) {
            Visit(Path.GetFullPath(path), Path.GetFullPath(projectDirectory), roots, files, new(StringComparer.Ordinal), new(StringComparer.Ordinal));
        }

        /// <summary>Traverses explicit imports and project references while keeping their evaluation anchor explicit.</summary>
        static void Visit(string path, string projectDirectory, HashSet<string> roots, HashSet<string> files,
            HashSet<string> visited, Dictionary<string, string> inherited) {
            files.Add(path);
            if (!File.Exists(path) || !visited.Add(path)) { return; }
            XDocument document = XDocument.Load(path);
            string text = document.ToString();
            if (document.Descendants().Any(node => node.Name.LocalName is "Exec" or "UsingTask" or "ReadLinesFromFile") ||
                text.Contains("[System.IO.", StringComparison.OrdinalIgnoreCase) || text.Contains("Exists(", StringComparison.OrdinalIgnoreCase)) {
                throw new NotSupportedException("Custom build tasks need an explicit dependency contract before caching: " + path);
            }
            Dictionary<string, string> properties = new(inherited, StringComparer.Ordinal) {
                ["MSBuildThisFileDirectory"] = Path.GetDirectoryName(path) + Path.DirectorySeparatorChar,
                ["MSBuildProjectDirectory"] = projectDirectory
            };
            foreach (XElement group in document.Descendants().Where(node => node.Name.LocalName == "PropertyGroup")) {
                foreach (XElement property in group.Elements()) {
                    if (group.Attribute("Condition") == null && property.Attribute("Condition") == null) {
                        properties[property.Name.LocalName] = property.Value;
                    }
                }
            }
            HashSet<string> generated = document.Descendants().Where(node => node.Name.LocalName == "WriteLinesToFile")
                .Select(node => Expand((string)node.Attribute("File") ?? string.Empty, properties)).ToHashSet(StringComparer.Ordinal);
            foreach (XElement node in document.Descendants()) {
                string kind = node.Name.LocalName;
                string value = kind == "Import" ? (string)node.Attribute("Project")
                    : kind is "Compile" or "ProjectReference" or "AdditionalFiles" or "EmbeddedResource" or "Analyzer" ? (string)node.Attribute("Include")
                    : kind == "HintPath" ? node.Value : null;
                if (string.IsNullOrWhiteSpace(value)) { continue; }
                foreach (string item in value.Split(';', StringSplitOptions.RemoveEmptyEntries)) {
                    string expanded = Expand(item, properties);
                    if (kind == "Compile" && generated.Contains(expanded) &&
                        (expanded.StartsWith("$(IntermediateOutputPath)", StringComparison.Ordinal) || expanded.StartsWith("$(BaseIntermediateOutputPath)", StringComparison.Ordinal))) {
                        continue;
                    }
                    if (expanded.Contains("$(", StringComparison.Ordinal) || expanded.Contains("@(", StringComparison.Ordinal) || expanded.Contains("%(", StringComparison.Ordinal)) {
                        throw new NotSupportedException("Unresolved dynamic engine input in " + path + ": " + item);
                    }
                    string anchor = kind == "Import" ? Path.GetDirectoryName(path) : projectDirectory;
                    string full = Path.GetFullPath(Path.Combine(anchor, expanded.Replace('\\', Path.DirectorySeparatorChar)));
                    int wildcard = full.IndexOfAny(new[] { '*', '?' });
                    if (wildcard >= 0) {
                        string directory = Path.GetDirectoryName(full[..wildcard]);
                        if (kind is "Import" or "ProjectReference") { throw new NotSupportedException("Wildcard project/import needs explicit dependencies: " + path); }
                        if (Directory.Exists(directory)) { roots.Add(directory); }
                        else { files.Add(Path.Combine(directory, ".missing-source-directory")); }
                        continue;
                    }
                    files.Add(full);
                    if (kind is "Import" or "ProjectReference") {
                        string nextProjectDirectory = kind == "ProjectReference" ? Path.GetDirectoryName(full) : projectDirectory;
                        if (kind == "ProjectReference") { roots.Add(nextProjectDirectory); }
                        Visit(full, nextProjectDirectory, roots, files, visited, properties);
                    }
                }
            }
        }

        /// <summary>Expands only known literal properties; unresolved expressions remain visible for refusal.</summary>
        static string Expand(string value, Dictionary<string, string> properties) {
            for (int iteration = 0; iteration < 16; iteration++) {
                string before = value;
                foreach (KeyValuePair<string, string> property in properties) {
                    value = value.Replace("$(" + property.Key + ")", property.Value, StringComparison.Ordinal);
                }
                if (value == before) { return value; }
            }
            throw new NotSupportedException("Recursive property expansion cannot be cached.");
        }
    }
}
