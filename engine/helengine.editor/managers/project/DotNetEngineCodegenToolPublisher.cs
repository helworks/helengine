using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace helengine.editor {
    /// <summary>
    /// Reads the Git commit and current source contents, then runs <c>dotnet publish</c> for the on-demand engine codegen build.
    /// </summary>
    public sealed class DotNetEngineCodegenToolPublisher : IEngineCodegenToolPublisher {
        /// <summary>
        /// Executable name used to read the submodule commit.
        /// </summary>
        const string GitExecutableName = "git";

        /// <summary>
        /// Executable name used to publish the codegen project.
        /// </summary>
        const string DotNetExecutableName = "dotnet";

        /// <summary>
        /// Configuration the on-demand build publishes in.
        /// </summary>
        const string PublishConfiguration = "Release";

        /// <inheritdoc />
        public string ReadCommit(string submoduleRootPath) {
            if (string.IsNullOrWhiteSpace(submoduleRootPath)) {
                throw new ArgumentException("Submodule root path must be provided.", nameof(submoduleRootPath));
            }

            ProcessStartInfo startInfo = new ProcessStartInfo {
                FileName = GitExecutableName,
                WorkingDirectory = submoduleRootPath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("rev-parse");
            startInfo.ArgumentList.Add("HEAD");

            Run(startInfo, out string stdout, out string stderr, out int exitCode);
            if (exitCode != 0) {
                throw new InvalidOperationException($"git rev-parse HEAD failed in '{submoduleRootPath}' with exit code {exitCode}. {stderr.Trim()}");
            }

            return stdout.Trim();
        }

        /// <inheritdoc />
        public string ReadSourceFingerprint(string submoduleRootPath) {
            if (string.IsNullOrWhiteSpace(submoduleRootPath)) {
                throw new ArgumentException("Submodule root path must be provided.", nameof(submoduleRootPath));
            }

            ProcessStartInfo startInfo = new() {
                FileName = GitExecutableName,
                WorkingDirectory = submoduleRootPath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("ls-files");
            startInfo.ArgumentList.Add("--cached");
            startInfo.ArgumentList.Add("--others");
            startInfo.ArgumentList.Add("--exclude-standard");
            startInfo.ArgumentList.Add("-z");
            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not launch git to enumerate codegen source inputs.");
            // Read raw text so NUL-delimited paths survive without line-ending normalization.
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            string output = outputTask.GetAwaiter().GetResult();
            string error = errorTask.GetAwaiter().GetResult();
            if (process.ExitCode != 0) {
                throw new InvalidOperationException($"git ls-files failed in '{submoduleRootPath}' with exit code {process.ExitCode}. {error.Trim()}");
            }

            using IncrementalHash fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (string relativePath in output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal)) {
                string inputPath = Path.Combine(submoduleRootPath, relativePath);
                if (!File.Exists(inputPath)) {
                    continue;
                }

                fingerprint.AppendData(Encoding.UTF8.GetBytes(relativePath));
                fingerprint.AppendData(new byte[] { 0 });
                using FileStream input = File.OpenRead(inputPath);
                fingerprint.AppendData(SHA256.HashData(input));
            }

            return Convert.ToHexString(fingerprint.GetHashAndReset());
        }

        /// <inheritdoc />
        public void Publish(string codegenProjectPath, string outputDirectoryPath) {
            if (string.IsNullOrWhiteSpace(codegenProjectPath)) {
                throw new ArgumentException("Codegen project path must be provided.", nameof(codegenProjectPath));
            }
            if (string.IsNullOrWhiteSpace(outputDirectoryPath)) {
                throw new ArgumentException("Output directory path must be provided.", nameof(outputDirectoryPath));
            }

            Directory.CreateDirectory(outputDirectoryPath);
            ProcessStartInfo startInfo = new ProcessStartInfo {
                FileName = DotNetExecutableName,
                WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(codegenProjectPath)) ?? Environment.CurrentDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("publish");
            startInfo.ArgumentList.Add(codegenProjectPath);
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(PublishConfiguration);
            startInfo.ArgumentList.Add("-o");
            startInfo.ArgumentList.Add(outputDirectoryPath);
            startInfo.ArgumentList.Add("--nologo");

            Run(startInfo, out string stdout, out string stderr, out int exitCode);
            if (exitCode != 0) {
                string output = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                throw new InvalidOperationException($"dotnet publish of '{codegenProjectPath}' failed with exit code {exitCode}. {output.Trim()}");
            }
        }

        /// <summary>
        /// Runs one process to exit, draining both streams so a chatty child cannot deadlock the pipes. It returns when the
        /// process exits rather than when its pipes close: a <c>dotnet publish</c> that starts a fresh MSBuild worker node
        /// leaves that warm node holding the pipes for its whole idle lifetime.
        /// </summary>
        /// <param name="startInfo">Configured start information with both output streams redirected.</param>
        /// <param name="stdout">Receives the captured standard output.</param>
        /// <param name="stderr">Receives the captured standard error.</param>
        /// <param name="exitCode">Receives the process exit code.</param>
        static void Run(ProcessStartInfo startInfo, out string stdout, out string stderr, out int exitCode) {
            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException($"Failed to launch '{startInfo.FileName}'.");
            EditorBuildProcessOutputCapture.Capture(process, out stdout, out stderr);
            exitCode = process.ExitCode;
        }
    }
}
