using helengine.media;
namespace helengine.media.linux;
/// <summary>Exact primary-video geometry and timeline obtained from the installed FFprobe.</summary>
public sealed class FfmpegVideoInfo {
    /// <summary>Stored raster width before orientation.</summary>
    public int Width {get;internal set;}
    /// <summary>Stored raster height before orientation.</summary>
    public int Height {get;internal set;}
    /// <summary>Seconds per integer presentation timestamp.</summary>
    public MediaTime TimeBase {get;internal set;}
    /// <summary>Original stream origin subtracted from decoded PTS to normalize source time.</summary>
    public long StartPts {get;internal set;}
    /// <summary>Exact normalized source duration.</summary>
    public MediaTime Duration {get;internal set;}
    /// <summary>Counterclockwise display-matrix orientation, without altering stored pixels.</summary>
    public int RotationDegrees {get;internal set;}
}
