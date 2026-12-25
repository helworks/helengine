using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Core texture with managed Direct3D 9 storage.</summary>
sealed class DirectX9Texture : RuntimeTexture {
    /// <summary>Uploads an RGBA8 asset without borrowing its source buffer.</summary>
    internal DirectX9Texture(DirectX9Surface surface, TextureAsset asset) {
        if (asset.ColorFormat != TextureAssetColorFormat.Rgba32) throw new NotSupportedException(asset.ColorFormat.ToString());
        OwnerDevice = surface.Device;
        Width = asset.Width;
        Height = asset.Height;
        IsEngineOwned = asset.IsEngineOwned;
        Resource = surface.Upload(asset.Colors, Width, Height);
    }

    /// <summary>Original device borrowed to reject cross-device detail bindings.</summary>
    internal Device OwnerDevice { get; }
    /// <summary>Borrowed texture handle for material and font binding.</summary>
    internal Texture Resource { get; }

    /// <summary>Releases the native texture and marks its runtime wrapper disposed.</summary>
    public override void Dispose() {
        Resource.Dispose();
        base.Dispose();
    }
}
