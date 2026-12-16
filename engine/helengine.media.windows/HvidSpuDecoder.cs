namespace helengine.media.windows;
/// <summary>Decodes independent mono SPU ADPCM packets to signed 16-bit reference samples.</summary>
static class HvidSpuDecoder {
    /// <summary>First predictor coefficients in the SPU's fixed 1/64 scale.</summary>
    static readonly int[] First=[0,60,115,98,122];
    /// <summary>Second predictor coefficients in the SPU's fixed 1/64 scale.</summary>
    static readonly int[] Second=[0,0,-52,-55,-60];
    /// <summary>Starts with cleared history; the required filter-zero first block makes packet seeking independent.</summary>
    public static short[] Decode(byte[] data) {
        if(data.Length==0 || data.Length%16!=0 || data[0]>>4!=0) {throw new InvalidDataException("SPU packet requires complete blocks and an independent predictor.");}
        short[] result=new short[data.Length/16*28];int history1=0,history2=0,at=0;
        for(int block=0;block<data.Length;block+=16) {
            int filter=data[block]>>4,shift=data[block]&15;
            if(filter>4 || shift>12 || data[block+1]!=0) {throw new InvalidDataException("Unsupported SPU ADPCM block header.");}
            for(int i=0;i<28;i++) {
                int nibble=(data[block+2+i/2]>>(i%2*4))&15;if(nibble>=8) {nibble-=16;}
                int value=((nibble<<12)>>shift)+((history1*First[filter]+history2*Second[filter]+32)>>6);
                value=Math.Clamp(value,short.MinValue,short.MaxValue);result[at++]=(short)value;history2=history1;history1=value;
            }
        }
        return result;
    }
}
