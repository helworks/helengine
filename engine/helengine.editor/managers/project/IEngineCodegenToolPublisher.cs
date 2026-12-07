namespace helengine.editor {
    /// <summary>
    /// Abstracts source inspection and publishing for the on-demand codegen build so provider behavior can be tested independently of compilation.
    /// </summary>
    public interface IEngineCodegenToolPublisher {
        /// <summary>
        /// Reads the checked-out commit of the codegen submodule.
        /// </summary>
        /// <param name="submoduleRootPath">Absolute submodule root path.</param>
        /// <returns>Full commit hash.</returns>
        string ReadCommit(string submoduleRootPath);

        /// <summary>
        /// Hashes the current contents and paths of tracked and nonignored untracked inputs, including project configuration and native templates.
        /// </summary>
        /// <param name="submoduleRootPath">Absolute source checkout whose publish inputs are fingerprinted.</param>
        /// <returns>Deterministic content fingerprint that changes independently of the checked-out commit.</returns>
        string ReadSourceFingerprint(string submoduleRootPath);

        /// <summary>
        /// Publishes the codegen project in Release into the supplied directory.
        /// </summary>
        /// <param name="codegenProjectPath">Absolute path to <c>codegen/codegen.csproj</c>.</param>
        /// <param name="outputDirectoryPath">Absolute publish output directory.</param>
        void Publish(string codegenProjectPath, string outputDirectoryPath);
    }
}
