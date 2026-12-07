using helengine.media;
namespace helengine.media.linux;
/// <summary>Owns one packed CPU RGBA frame independently of its source cursor.</summary>
sealed class LinuxRgbaVideoSurface : IVideoSurface {
    /// <summary>Only retained pixel allocation, released when the frame lease is disposed.</summary>
    byte[] Pixels;
    /// <summary>Transfers ownership of an exactly sized decoded frame.</summary>
    public LinuxRgbaVideoSurface(int width,int height,byte[] pixels) {Width=width;Height=height;Pixels=pixels;}
    /// <summary>Stored pixel width before metadata rotation.</summary>
    public int Width {get;}
    /// <summary>Stored pixel height before metadata rotation.</summary>
    public int Height {get;}
    /// <summary>Returns this frame's pixels only while the independent lease remains alive.</summary>
    public ReadOnlyMemory<byte> ReadRgba() {ObjectDisposedException.ThrowIf(Pixels==null,this);return Pixels;}
    /// <summary>Releases the retained pixel reference; existing callers own their borrowed-memory lifetime.</summary>
    public void Dispose() {Pixels=null;}
}
