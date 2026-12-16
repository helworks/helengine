using System.Buffers.Binary;
namespace helengine.media.windows;
/// <summary>Validates HVID v1 bytes and uses its sparse index for bounded random packet access.</summary>
sealed class HvidFile {
    /// <summary>Borrowed seekable stream held open by the media cursor.</summary>
    readonly Stream Stream;
    /// <summary>Offsets for frames zero, fifteen, thirty and so on.</summary>
    readonly long[] Index;
    /// <summary>Maximum aligned packet size advertised by the header.</summary>
    readonly uint MaxPacketBytes;
    /// <summary>Exclusive end of the contiguous packet area.</summary>
    readonly long IndexOffset;
    /// <summary>Reads and verifies the fixed header and complete sparse seek index.</summary>
    public HvidFile(Stream stream) {
        Stream=stream ?? throw new ArgumentNullException(nameof(stream));
        if(!stream.CanRead || !stream.CanSeek || stream.Length<2048) {throw new InvalidDataException("HVID requires a seekable complete file.");}
        byte[] h=new byte[96];stream.Position=0;stream.ReadExactly(h);
        if(!h.AsSpan(0,4).SequenceEqual("HVID"u8) || U16(h,4)!=1 || U16(h,6)!=96 || U32(h,8)!=2048 || HvidCrc32.Compute(h.AsSpan(0,92))!=U32(h,92)) {throw new InvalidDataException("Invalid HVID header or CRC.");}
        Width=U16(h,12);Height=U16(h,14);DisplayAspectNumerator=U32(h,16);DisplayAspectDenominator=U32(h,20);FpsNumerator=U32(h,24);FpsDenominator=U32(h,28);
        FrameCount=U32(h,48);DurationSamples=U32(h,52);MaxPacketBytes=U32(h,56);uint indexCount=U32(h,60);ulong indexOffset=BinaryPrimitives.ReadUInt64LittleEndian(h.AsSpan(64));ulong fileSize=BinaryPrimitives.ReadUInt64LittleEndian(h.AsSpan(72));
        if(Width==0 || Height==0 || Width>320 || Height>240 || Width%16!=0 || Height%16!=0 || DisplayAspectNumerator==0 || DisplayAspectDenominator==0 || FpsNumerator==0 || FpsDenominator==0 || FpsDenominator>100000 || (System.Numerics.BigInteger)FpsNumerator<10*(System.Numerics.BigInteger)FpsDenominator || (System.Numerics.BigInteger)FpsNumerator>30*(System.Numerics.BigInteger)FpsDenominator || !h.AsSpan(32,4).SequenceEqual("BSV2"u8) || !h.AsSpan(36,4).SequenceEqual("SPUA"u8) || U32(h,40)!=22050 || U16(h,44)!=1 || U16(h,46)!=4 || FrameCount==0 || FrameCount>1000000 || DurationSamples==0 || U32(h,84)!=0 || U32(h,88)!=0) {throw new InvalidDataException("Unsupported HVID v1 parameters.");}
        if(MaxPacketBytes<2048 || MaxPacketBytes>20480 || MaxPacketBytes%2048!=0 || fileSize!=(ulong)stream.Length || indexOffset<2048 || indexOffset%2048!=0 || indexOffset>fileSize || indexCount!=((ulong)FrameCount+14)/15 || (ulong)indexCount*16!=fileSize-indexOffset || (ulong)FrameCount>(indexOffset-2048)/2048 || (System.Numerics.BigInteger)MaxPacketBytes/2048*FpsNumerator>150*(System.Numerics.BigInteger)FpsDenominator || ((System.Numerics.BigInteger)FrameCount*22050*FpsDenominator+FpsNumerator-1)/FpsNumerator!=DurationSamples) {throw new InvalidDataException("Inconsistent HVID sizes, duration or index.");}
        IndexOffset=(long)indexOffset;byte[] index=new byte[checked((int)indexCount*16)];stream.Position=IndexOffset;stream.ReadExactly(index);
        if(HvidCrc32.Compute(index)!=U32(h,80)) {throw new InvalidDataException("HVID index CRC mismatch.");}
        Index=new long[indexCount];long previous=0;
        for(int i=0;i<Index.Length;i++) {
            int at=i*16;ulong offset=BinaryPrimitives.ReadUInt64LittleEndian(index.AsSpan(at+8));uint frame=checked((uint)i*15);
            if(U32(index,at)!=frame || U32(index,at+4)!=Pts(frame) || offset<2048 || offset>=(ulong)IndexOffset || offset%2048!=0 || offset<=(ulong)previous || i==0 && offset!=2048) {throw new InvalidDataException("Invalid HVID seek index entry.");}
            Index[i]=(long)offset;previous=(long)offset;
        }
        byte[] padding=new byte[2048-96];stream.Position=96;stream.ReadExactly(padding);
        if(padding.Any(value=>value!=0)) {throw new InvalidDataException("HVID header padding must be zero.");}
    }
    /// <summary>Stored video width.</summary>
    public int Width {get;}
    /// <summary>Stored video height.</summary>
    public int Height {get;}
    /// <summary>Authored display aspect numerator, retained independently of stored dimensions.</summary>
    public uint DisplayAspectNumerator {get;}
    /// <summary>Authored display aspect denominator.</summary>
    public uint DisplayAspectDenominator {get;}
    /// <summary>Exact frame-rate numerator.</summary>
    public uint FpsNumerator {get;}
    /// <summary>Exact frame-rate denominator.</summary>
    public uint FpsDenominator {get;}
    /// <summary>Total number of independently compressed frames.</summary>
    public uint FrameCount {get;}
    /// <summary>Number of valid source samples, excluding final ADPCM block padding.</summary>
    public uint DurationSamples {get;}
    /// <summary>Computes the contract's integer sample presentation timestamp without floating point.</summary>
    public uint Pts(uint frame) => checked((uint)((System.Numerics.BigInteger)frame*22050*FpsDenominator/FpsNumerator));
    /// <summary>Rounds a frame's presentation position down to an independently decodable ADPCM boundary.</summary>
    public uint AudioStart(uint frame) => Pts(frame)/28*28;
    /// <summary>Finds one packet by scanning at most fourteen records after its sparse index entry.</summary>
    public HvidPacket ReadPacket(uint frame) {
        if(frame>=FrameCount) {throw new ArgumentOutOfRangeException(nameof(frame));}
        uint first=frame/15*15;long offset=Index[frame/15];HvidPacket result=null;
        for(uint current=first;current<=frame;current++) {result=ReadAt(offset,current);offset=result.NextOffset;}
        return result;
    }
    /// <summary>Verifies one packet's lengths, exact timing, padding, CRC and independent audio reset.</summary>
    HvidPacket ReadAt(long offset,uint frame) {
        if(offset<2048 || offset>IndexOffset-32 || offset%2048!=0) {throw new InvalidDataException("HVID packet offset is invalid.");}
        byte[] header=new byte[32];Stream.Position=offset;Stream.ReadExactly(header);
        uint audio=U32(header,16),video=U32(header,20),total=U32(header,24);long payload=(long)audio+video;
        uint audioEnd=frame+1<FrameCount?AudioStart(frame+1):checked((DurationSamples+27)/28*28);
        if(!header.AsSpan(0,4).SequenceEqual("FRM1"u8) || U32(header,4)!=frame || U32(header,8)!=Pts(frame) || U32(header,12)!=AudioStart(frame) || total<32 || total>MaxPacketBytes || total%2048!=0 || offset+total>IndexOffset || ((payload+32+2047)/2048)*2048!=total || audio==0 || audio%16!=0 || (ulong)audio/16*28!=audioEnd-AudioStart(frame) || video<8 || video%2!=0) {throw new InvalidDataException("Invalid HVID packet lengths or timing.");}
        byte[] data=new byte[checked((int)total-32)];Stream.ReadExactly(data);
        if(HvidCrc32.Compute(header.AsSpan(0,28),data.AsSpan(0,(int)payload))!=U32(header,28) || data.AsSpan((int)payload).ContainsAnyExcept((byte)0)) {throw new InvalidDataException("HVID packet CRC or padding mismatch.");}
        if((data[0]>>4)!=0) {throw new InvalidDataException("HVID packet must reset its audio predictor.");}
        for(int i=0;i<audio;i+=16) {if(data[i+1]!=0 || data[i]>>4>4 || (data[i]&15)>12) {throw new InvalidDataException("Invalid SPU ADPCM block.");}}
        if(U16(data,(int)audio+2)!=0x3800 || U16(data,(int)audio+4) is <1 or >63 || U16(data,(int)audio+6)!=2) {throw new InvalidDataException("HVID video requires a complete BS v2 frame.");}
        long next=offset+total;
        if(frame+1==FrameCount && next!=IndexOffset || (frame+1)%15==0 && frame+1<FrameCount && next!=Index[(frame+1)/15]) {throw new InvalidDataException("HVID packet sequence does not meet its index.");}
        return new() {FrameNumber=frame,Pts=Pts(frame),FirstAudioSample=AudioStart(frame),NextOffset=next,Audio=data.AsSpan(0,(int)audio).ToArray(),Video=data.AsSpan((int)audio,(int)video).ToArray()};
    }
    /// <summary>Reads an unaligned little-endian 16-bit field.</summary>
    static ushort U16(byte[] data,int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
    /// <summary>Reads an unaligned little-endian 32-bit field.</summary>
    static uint U32(byte[] data,int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
}
