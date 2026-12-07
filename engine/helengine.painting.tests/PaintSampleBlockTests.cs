namespace helengine.painting.tests {
    /// <summary>Binary authored channels must not be quantized or fabricated on import.</summary>
    public sealed class PaintSampleBlockTests {
        /// <summary>Coordinate-space resource identity used by all samples in this block.</summary>
        const string Space="1111111111111111111111111111111111111111111111111111111111111111";
        /// <summary>Checks every input channel bitwise, including negative zero and subnormal doubles.</summary>
        [Fact] public void RoundTripPreservesEveryBinary64ChannelAndAvailability() {
            PaintSample sample=new PaintSample { Index=17,X=-0.0,Y=double.Epsilon,Pressure=0.12345678901234567,Time=987654321.1234567,Altitude=0.6,Azimuth=1.2 };
            using var block=new PaintSampleBlock(Space,new[]{sample},new[]{15u},1024);
            using var resource=block.ToResource(1024);
            using var restored=PaintSampleBlock.FromResource(resource,1024);
            PaintSample actual=restored.GetSample(0);
            Assert.Equal(17,actual.Index); Assert.Equal(15u,restored.GetAvailableChannels(0));Assert.Equal(Space,restored.CoordinateSpace);
            Assert.Equal(BitConverter.DoubleToInt64Bits(sample.X),BitConverter.DoubleToInt64Bits(actual.X));
            Assert.Equal(BitConverter.DoubleToInt64Bits(sample.Y),BitConverter.DoubleToInt64Bits(actual.Y));
            Assert.Equal(BitConverter.DoubleToInt64Bits(sample.Pressure),BitConverter.DoubleToInt64Bits(actual.Pressure));
            Assert.Equal(BitConverter.DoubleToInt64Bits(sample.Time),BitConverter.DoubleToInt64Bits(actual.Time));
            Assert.Equal(BitConverter.DoubleToInt64Bits(sample.Altitude),BitConverter.DoubleToInt64Bits(actual.Altitude));
            Assert.Equal(BitConverter.DoubleToInt64Bits(sample.Azimuth),BitConverter.DoubleToInt64Bits(actual.Azimuth));
            byte[] payload=resource.CopyPayload();Assert.Equal(new byte[]{0,0,0,0,0,0,0,128},payload.Skip(48).Take(8));
        }
        /// <summary>Legacy inclination zero is preserved as data, without claiming it was measured.</summary>
        [Fact] public void MissingInclinationRemainsExplicitAndInputIsOwned() {
            PaintSample[] samples={new PaintSample{Index=0,X=1,Y=2,Pressure=1,Time=3}};uint[] channels={3};
            using var block=new PaintSampleBlock(Space,samples,channels,1024); samples[0].X=99;channels[0]=15;
            using var resource=block.ToResource(1024);using var restored=PaintSampleBlock.FromResource(resource,1024);
            Assert.Equal(1,restored.GetSample(0).X);Assert.Equal(3u,restored.GetAvailableChannels(0));Assert.Equal(0,restored.GetSample(0).Altitude);
        }
        /// <summary>Rejects impossible allocations, nonfinite authored input and unsupported mandatory schemas.</summary>
        [Fact] public void RejectsInvalidChannelsVersionsCountsAndSamples() {
            PaintSample[] samples={new PaintSample{Pressure=1}};
            Assert.Throws<ArgumentException>(()=>new PaintSampleBlock(Space,samples,new[]{16u},1024));
            Assert.Throws<ArgumentException>(()=>new PaintSampleBlock(Space,samples,new[]{3u},151));
            samples[0].Time=double.NaN;Assert.Throws<ArgumentException>(()=>new PaintSampleBlock(Space,samples,new[]{3u},1024));
            samples[0].Time=0;
            using var block=new PaintSampleBlock(Space,samples,new[]{3u},1024);using var valid=block.ToResource(1024);byte[] bytes=valid.CopyPayload();
            using var unknown=new PaintResourceBlock(PaintResourceKind.SampleBlock,2,bytes,1024);
            Assert.Throws<FormatException>(()=>PaintSampleBlock.FromResource(unknown,1024));
            Array.Fill(bytes,(byte)255,32,4);using var corrupt=new PaintResourceBlock(PaintResourceKind.SampleBlock,1,bytes,1024);
            Assert.Throws<FormatException>(()=>PaintSampleBlock.FromResource(corrupt,1024));
        }
    }
}
