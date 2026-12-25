using System.Runtime.CompilerServices;

namespace helengine.directx9;

/// <summary>Renderer-local policy keyed by the existing Core camera instance, independent of masks and camera order.</summary>
public partial class DirectX9Renderer3D {
    /// <summary>Allocated only for an explicit choice. Weak keys allow a camera to leave the scene without manual cleanup.</summary>
    ConditionalWeakTable<ICamera, StrongBox<bool>> CameraFrustumOverrides;
    /// <summary>Snapshot for one camera's 3D traversal. The hot drawable path performs no dictionary lookup.</summary>
    bool CullInCurrentCamera;

    /// <summary>Configure before drawing. True and false override the renderer setting. Null restores inheritance.</summary>
    public void SetCameraFrustumCulling(ICamera camera, bool? enabled) {
        ArgumentNullException.ThrowIfNull(camera);
        if (enabled.HasValue) {
            var settings = CameraFrustumOverrides ??= new();
            if (settings.TryGetValue(camera, out var current)) current.Value = enabled.Value;
            else settings.Add(camera, new StrongBox<bool>(enabled.Value));
        } else {
            CameraFrustumOverrides?.Remove(camera);
        }
    }

    /// <summary>Returns only the explicit choice for the supplied instance, or null when it inherits the renderer setting.</summary>
    public bool? GetCameraFrustumCulling(ICamera camera) {
        ArgumentNullException.ThrowIfNull(camera);
        return CameraFrustumOverrides != null && CameraFrustumOverrides.TryGetValue(camera, out var choice)
            ? choice.Value : null;
    }

    /// <summary>Effective value for the next camera pass, falling back to FrustumCullingEnabled.</summary>
    public bool IsFrustumCullingEnabled(ICamera camera) => GetCameraFrustumCulling(camera) ?? FrustumCullingEnabled;
}
