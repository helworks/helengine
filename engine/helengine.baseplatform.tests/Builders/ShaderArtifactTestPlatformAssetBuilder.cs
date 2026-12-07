using helengine.baseplatform.Builders;
using helengine.baseplatform.Definitions;
using helengine.baseplatform.Descriptors;
using helengine.baseplatform.Reporting;
using helengine.baseplatform.Requests;
using helengine.baseplatform.Results;

namespace helengine.baseplatform.tests.Builders;

/// <summary>
/// Raw-shader test builder that also publishes the shader artifact capability, mirroring builders that compile every
/// material-reported shader themselves instead of consuming the editor's built-in shader packages.
/// </summary>
public sealed class ShaderArtifactTestPlatformAssetBuilder : IPlatformAssetBuilder, IPlatformShaderArtifactBuilder {
    /// <summary>
    /// Supplies the schema, material payload and build behavior shared with the plain test builder.
    /// </summary>
    readonly TestPlatformAssetBuilder MaterialBuilder = new();

    /// <summary>
    /// Gets the descriptor of the wrapped test builder.
    /// </summary>
    public PlatformBuilderDescriptor Descriptor => MaterialBuilder.Descriptor;

    /// <summary>
    /// Gets the raw-shader-backed definition of the wrapped test builder.
    /// </summary>
    public PlatformDefinition Definition => MaterialBuilder.Definition;

    /// <summary>
    /// Delegates material cooking to the wrapped test builder.
    /// </summary>
    /// <param name="request">Material translation request.</param>
    /// <returns>Cooked material payload and its shader dependencies.</returns>
    public PlatformMaterialCookResult CookMaterial(PlatformMaterialCookRequest request) {
        return MaterialBuilder.CookMaterial(request);
    }

    /// <summary>
    /// Scene packaging never invokes shader artifact cooking; the editor cook service does so after packaging.
    /// </summary>
    /// <param name="request">Shader artifact cook request.</param>
    /// <returns>Never returns.</returns>
    public PlatformShaderArtifactCookResult CookShaderArtifacts(PlatformShaderArtifactCookRequest request) {
        throw new InvalidOperationException("Scene packaging must not cook shader artifacts.");
    }

    /// <summary>
    /// Delegates build reporting to the wrapped test builder.
    /// </summary>
    /// <param name="request">Platform build request.</param>
    /// <param name="progressReporter">Build progress reporter.</param>
    /// <param name="diagnosticReporter">Build diagnostic reporter.</param>
    /// <param name="cancellationToken">Build cancellation token.</param>
    /// <returns>Completed test build report.</returns>
    public Task<PlatformBuildReport> BuildAsync(
        PlatformBuildRequest request,
        IPlatformBuildProgressReporter progressReporter,
        IPlatformBuildDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken) {
        return MaterialBuilder.BuildAsync(request, progressReporter, diagnosticReporter, cancellationToken);
    }
}
