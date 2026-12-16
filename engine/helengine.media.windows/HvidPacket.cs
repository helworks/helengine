namespace helengine.media.windows;
/// <summary>One verified independently decodable HVID frame packet.</summary>
sealed class HvidPacket {
    /// <summary>Zero-based video frame number.</summary>
    public uint FrameNumber {get;init;}
    /// <summary>Presentation time measured in 22050 Hz source samples.</summary>
    public uint Pts {get;init;}
    /// <summary>First source sample represented by the packet's SPU blocks.</summary>
    public uint FirstAudioSample {get;init;}
    /// <summary>Offset of the following aligned packet.</summary>
    public long NextOffset {get;init;}
    /// <summary>Owned SPU ADPCM payload without container padding.</summary>
    public byte[] Audio {get;init;}
    /// <summary>Owned complete BS v2 frame, including its eight-byte header.</summary>
    public byte[] Video {get;init;}
}
