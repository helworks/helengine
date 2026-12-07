namespace helengine.capture.linux.tests;

/// <summary>Verifies that DirectColor channel fields are mapped through their colormap ramps instead of being used as intensities.</summary>
public sealed class X11DirectColorConverterTests {
    /// <summary>Builds 256-entry ramps: red inverted, green halved, blue identity.</summary>
    static X11ChannelTables Ramps() {
        var red=new byte[256];var green=new byte[256];var blue=new byte[256];
        for(int i=0;i<256;i++) { red[i]=(byte)(255-i);green[i]=(byte)(i/2);blue[i]=(byte)i; }
        return new X11ChannelTables(red,green,blue);
    }
    /// <summary>32-bit little-endian rows use the ramps per channel, skip row padding and force opaque alpha.</summary>
    [Fact] public void MapsChannelIndicesThroughRamps() {
        byte[] actual=X11RgbaConverter.ConvertDirectColor([77,200,10,0,99,99,99,99,0,0,255,0,88,88,88,88],1,2,8,32,0,0xff0000,0xff00,0xff,Ramps());
        Assert.Equal(new byte[]{245,100,77,255,0,0,0,255},actual);
    }
    /// <summary>Big-endian storage and 16-bit 5:6:5 fields index ramps sized to their masks.</summary>
    [Fact] public void HonorsByteOrderAndNarrowMasks() {
        Assert.Equal(new byte[]{245,100,77,255},X11RgbaConverter.ConvertDirectColor([0,10,200,77],1,1,4,32,1,0xff0000,0xff00,0xff,Ramps()));
        var red=new byte[32];var green=new byte[64];var blue=new byte[32];
        red[31]=11;green[0]=22;blue[1]=33;
        Assert.Equal(new byte[]{11,22,33,255},X11RgbaConverter.ConvertDirectColor([0x01,0xf8],1,1,2,16,0,0xf800,0x07e0,0x001f,new X11ChannelTables(red,green,blue)));
    }
    /// <summary>Ramps shorter than the mask range and malformed storage fail instead of producing guessed colors.</summary>
    [Fact] public void RejectsShortRampsAndInvalidStorage() {
        var shortRamps=new X11ChannelTables(new byte[255],new byte[256],new byte[256]);
        Assert.Throws<ArgumentException>(()=>X11RgbaConverter.ConvertDirectColor([0,0,0,0],1,1,4,32,0,0xff0000,0xff00,0xff,shortRamps));
        Assert.Throws<NotSupportedException>(()=>X11RgbaConverter.ConvertDirectColor([0,0,0,0],1,1,4,8,0,0xff0000,0xff00,0xff,Ramps()));
        Assert.Throws<ArgumentException>(()=>X11RgbaConverter.ConvertDirectColor([0,0],1,1,4,32,0,0xff0000,0xff00,0xff,Ramps()));
        Assert.Throws<ArgumentException>(()=>X11RgbaConverter.ConvertDirectColor([0,0,0,0],1,1,4,32,0,0xff,0xff,0xff0000,Ramps()));
        Assert.Throws<ArgumentNullException>(()=>X11RgbaConverter.ConvertDirectColor([0,0,0,0],1,1,4,32,0,0xff0000,0xff00,0xff,null));
    }
}
