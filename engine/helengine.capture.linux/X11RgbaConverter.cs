namespace helengine.capture.linux;

/// <summary>Converts supported TrueColor and DirectColor XImage storage into independent, tightly packed opaque RGBA.</summary>
static class X11RgbaConverter {
    /// <summary>
    /// Converts DirectColor storage: each channel field is an index into that channel's colormap ramp, so the displayed
    /// value is <c>table[index]</c>. Storage, byte order and masks are validated exactly as for TrueColor, and every
    /// table must cover the largest index its mask can encode.
    /// </summary>
    internal static byte[] ConvertDirectColor(byte[] source,int width,int height,int stride,int bitsPerPixel,int byteOrder,ulong redMask,ulong greenMask,ulong blueMask,X11ChannelTables tables) {
        ArgumentNullException.ThrowIfNull(tables);
        if(bitsPerPixel is not (16 or 24 or 32)) { throw new NotSupportedException($"XImage storage of {bitsPerPixel} bits per pixel is unsupported."); }
        if(byteOrder is not (0 or 1)) { throw new NotSupportedException("Unsupported XImage byte order."); }
        int bytesPerPixel=bitsPerPixel/8;
        if(width<=0 || height<=0 || stride<checked(width*bytesPerPixel) || source.Length<checked(stride*height)) { throw new ArgumentException("XImage dimensions, row stride or storage length are invalid."); }
        ValidateMask(redMask,bitsPerPixel);ValidateMask(greenMask,bitsPerPixel);ValidateMask(blueMask,bitsPerPixel);
        if((redMask&greenMask)!=0 || (redMask&blueMask)!=0 || (greenMask&blueMask)!=0) { throw new ArgumentException("XImage color masks overlap."); }
        ValidateTable(tables.Red,redMask);ValidateTable(tables.Green,greenMask);ValidateTable(tables.Blue,blueMask);
        var result=new byte[checked(width*height*4)];
        int redShift=System.Numerics.BitOperations.TrailingZeroCount(redMask),greenShift=System.Numerics.BitOperations.TrailingZeroCount(greenMask),blueShift=System.Numerics.BitOperations.TrailingZeroCount(blueMask);
        for(int y=0;y<height;y++) {
            for(int x=0;x<width;x++) {
                int start=y*stride+x*bytesPerPixel;
                ulong pixel=0;
                for(int b=0;b<bytesPerPixel;b++) {
                    int shift=byteOrder==0 ? b*8 : (bytesPerPixel-b-1)*8;
                    pixel|=(ulong)source[start+b]<<shift;
                }
                int target=(y*width+x)*4;
                result[target]=tables.Red[(int)((pixel&redMask)>>redShift)];
                result[target+1]=tables.Green[(int)((pixel&greenMask)>>greenShift)];
                result[target+2]=tables.Blue[(int)((pixel&blueMask)>>blueShift)];
                result[target+3]=255;
            }
        }
        return result;
    }
    /// <summary>Requires a channel table with one entry for every index the channel mask can encode.</summary>
    static void ValidateTable(byte[] table,ulong mask) {
        ulong maximum=mask>>System.Numerics.BitOperations.TrailingZeroCount(mask);
        if(table==null || (ulong)table.Length<=maximum) { throw new ArgumentException("A DirectColor channel table does not cover every index its mask can encode."); }
    }
    /// <summary>Converts each pixel using the server's stride, byte order and visual channel masks.</summary>
    internal static byte[] Convert(byte[] source,int width,int height,int stride,int bitsPerPixel,int byteOrder,ulong redMask,ulong greenMask,ulong blueMask) {
        if(bitsPerPixel is not (16 or 24 or 32)) { throw new NotSupportedException($"XImage storage of {bitsPerPixel} bits per pixel is unsupported."); }
        if(byteOrder is not (0 or 1)) { throw new NotSupportedException("Unsupported XImage byte order."); }
        int bytesPerPixel=bitsPerPixel/8;
        if(width<=0 || height<=0 || stride<checked(width*bytesPerPixel) || source.Length<checked(stride*height)) { throw new ArgumentException("XImage dimensions, row stride or storage length are invalid."); }
        ValidateMask(redMask,bitsPerPixel);ValidateMask(greenMask,bitsPerPixel);ValidateMask(blueMask,bitsPerPixel);
        if((redMask&greenMask)!=0 || (redMask&blueMask)!=0 || (greenMask&blueMask)!=0) { throw new ArgumentException("XImage color masks overlap."); }
        var result=new byte[checked(width*height*4)];
        if(bitsPerPixel==32 && byteOrder==0 && redMask==0xff0000 && greenMask==0xff00 && blueMask==0xff) {
            ConvertBgrx32(source,result,width,height,stride);
            return result;
        }
        for(int y=0;y<height;y++) {
            for(int x=0;x<width;x++) {
                int start=y*stride+x*bytesPerPixel;
                ulong pixel=0;
                for(int b=0;b<bytesPerPixel;b++) {
                    int shift=byteOrder==0 ? b*8 : (bytesPerPixel-b-1)*8;
                    pixel|=(ulong)source[start+b]<<shift;
                }
                int target=(y*width+x)*4;
                result[target]=Channel(pixel,redMask);result[target+1]=Channel(pixel,greenMask);result[target+2]=Channel(pixel,blueMask);result[target+3]=255;
            }
        }
        return result;
    }
    /// <summary>Copies the usual little-endian desktop layout directly, avoiding mask scaling for already eight-bit channels.</summary>
    static void ConvertBgrx32(byte[] source,byte[] target,int width,int height,int stride) {
        for(int y=0;y<height;y++) {
            int native=y*stride,rgba=y*width*4;
            for(int x=0;x<width;x++) {
                target[rgba]=source[native+2];target[rgba+1]=source[native+1];target[rgba+2]=source[native];target[rgba+3]=255;
                native+=4;rgba+=4;
            }
        }
    }
    /// <summary>Rejects absent, noncontiguous or out-of-range TrueColor channel masks.</summary>
    static void ValidateMask(ulong mask,int bitsPerPixel) {
        if(mask==0 || (mask>>bitsPerPixel)!=0) { throw new ArgumentException("XImage color mask is absent or exceeds its pixel storage."); }
        ulong normalized=mask>>System.Numerics.BitOperations.TrailingZeroCount(mask);
        if((normalized&(normalized+1))!=0) { throw new ArgumentException("XImage color mask must be contiguous."); }
    }
    /// <summary>Scales a packed channel to eight bits with nearest-integer rounding.</summary>
    static byte Channel(ulong pixel,ulong mask) {
        int shift=System.Numerics.BitOperations.TrailingZeroCount(mask);
        ulong maximum=mask>>shift;
        return (byte)((((pixel&mask)>>shift)*255+maximum/2)/maximum);
    }
}
