namespace helengine.painting {
    /// <summary>Immutable bounded samples in one coordinate space; binary64 channels retain original bits.</summary>
    public sealed class PaintSampleBlock : IDisposable {
        /// <summary>Coordinate identity, count and fixed version-one unit convention.</summary>
        const int HeaderLength = 40;
        /// <summary>Index, availability and six IEEE binary64 channels per sample.</summary>
        const int SampleLength = 56;
        /// <summary>Owned samples in explicit input order.</summary>
        [NativeOwnedMember] PaintSample[] Samples;
        /// <summary>Owned per-sample availability: pressure=1, time=2, altitude=4, azimuth=8; position is mandatory.</summary>
        [NativeOwnedMember] uint[] Channels;
        /// <summary>Copies input after checking wire capacity and authored values; absent channels remain exact finite bytes.</summary>
        public PaintSampleBlock(string coordinateSpace, [NativeNoEscape] PaintSample[] samples, [NativeNoEscape] uint[] channels, int maximumBytes) {
            if (!PaintStoreHashBytes.IsHash(coordinateSpace) || coordinateSpace == PaintStoreHashBytes.ZeroHash || samples == null || channels == null || samples.Length != channels.Length || maximumBytes < PaintResourceBlock.PrefixLength + HeaderLength || samples.Length > (maximumBytes - PaintResourceBlock.PrefixLength - HeaderLength) / SampleLength) throw new ArgumentException("Invalid or oversized sample block.");
            for (int i = 0; i < samples.Length; i++) {
                if (!Valid(samples[i]) || channels[i] > 15 || (i > 0 && samples[i].Index <= samples[i - 1].Index)) throw new ArgumentException("Invalid authored sample or channel availability.");
            }
            CoordinateSpace = coordinateSpace;
            try { Samples = new PaintSample[samples.Length]; Array.Copy(samples, Samples, samples.Length); Channels = new uint[channels.Length]; Array.Copy(channels, Channels, channels.Length); }
            catch { Dispose(); throw; }
        }
        /// <summary>Immutable resource identity defining local or sheet-space coordinates and their geometry.</summary>
        public string CoordinateSpace { get; }
        /// <summary>Number of retained samples in this independently bounded block.</summary>
        public int Count { get { CheckAlive(); return Samples.Length; } }
        /// <summary>Returns a value copy, preserving all fixed binary64 channels.</summary>
        public PaintSample GetSample(int index) { CheckAlive(); return Samples[index]; }
        /// <summary>Returns measured-channel flags without inferring availability from numerical values.</summary>
        public uint GetAvailableChannels(int index) { CheckAlive(); return Channels[index]; }
        /// <summary>Encodes document coordinates, normalized pressure, seconds and radians without numeric-policy quantization.</summary>
        [NativeOwnedReturn] public PaintResourceBlock ToResource(int maximumBytes) {
            CheckAlive();
            if (maximumBytes < PaintResourceBlock.PrefixLength + HeaderLength || Samples.Length > (maximumBytes - PaintResourceBlock.PrefixLength - HeaderLength) / SampleLength) throw new ArgumentException("Sample block exceeds encoding policy.");
            byte[] bytes = new byte[HeaderLength + SampleLength * Samples.Length];
            try {
                PaintStoreHashBytes.Write(bytes, 0, CoordinateSpace); PaintStoreBinary.Write32(bytes, 32, (uint)Samples.Length); PaintStoreBinary.Write32(bytes, 36, 1);
                for (int i = 0; i < Samples.Length; i++) {
                    int offset = HeaderLength + i * SampleLength; PaintSample sample = Samples[i];
                    PaintStoreBinary.Write32(bytes, offset, (uint)sample.Index); PaintStoreBinary.Write32(bytes, offset + 4, Channels[i]);
                    WriteDouble(bytes, offset + 8, sample.X); WriteDouble(bytes, offset + 16, sample.Y); WriteDouble(bytes, offset + 24, sample.Pressure);
                    WriteDouble(bytes, offset + 32, sample.Time); WriteDouble(bytes, offset + 40, sample.Altitude); WriteDouble(bytes, offset + 48, sample.Azimuth);
                }
                return new PaintResourceBlock(PaintResourceKind.SampleBlock, 1, bytes, maximumBytes);
            } finally { NativeOwnership.Release(ref bytes); }
        }
        /// <summary>Rejects unsupported sample semantics and validates counts before allocating sample arrays.</summary>
        [NativeOwnedReturn] public static PaintSampleBlock FromResource([NativeNoEscape] PaintResourceBlock resource, int maximumBytes) {
            if (resource == null || resource.Kind != PaintResourceKind.SampleBlock || resource.Schema != 1 || maximumBytes < PaintResourceBlock.PrefixLength || resource.PayloadLength < HeaderLength || resource.PayloadLength > maximumBytes - PaintResourceBlock.PrefixLength) throw new FormatException("Unsupported or oversized sample resource.");
            byte[] bytes = resource.CopyPayload(); PaintSample[] samples = null; uint[] channels = null;
            try {
                uint count = PaintStoreBinary.Read32(bytes, 32);
                if (PaintStoreBinary.Read32(bytes, 36) != 1 || count > (bytes.Length - HeaderLength) / SampleLength || bytes.Length - HeaderLength != (long)count * SampleLength) throw new FormatException("Invalid sample count or units.");
                string space = PaintStoreHashBytes.Read(bytes, 0);
                if (space == PaintStoreHashBytes.ZeroHash) throw new FormatException("Sample coordinate space is missing.");
                samples = new PaintSample[(int)count]; channels = new uint[(int)count];
                for (int i = 0; i < (int)count; i++) {
                    int offset = HeaderLength + i * SampleLength;
                    PaintSample sample = new PaintSample { Index = (int)PaintStoreBinary.Read32(bytes, offset), X = ReadDouble(bytes, offset + 8), Y = ReadDouble(bytes, offset + 16), Pressure = ReadDouble(bytes, offset + 24), Time = ReadDouble(bytes, offset + 32), Altitude = ReadDouble(bytes, offset + 40), Azimuth = ReadDouble(bytes, offset + 48) };
                    uint available = PaintStoreBinary.Read32(bytes, offset + 4);
                    if (!Valid(sample) || available > 15 || (i > 0 && sample.Index <= samples[i - 1].Index)) throw new FormatException("Invalid authored sample data.");
                    samples[i] = sample; channels[i] = available;
                }
                return new PaintSampleBlock(space, samples, channels, maximumBytes);
            } finally { NativeOwnership.Release(ref bytes); NativeOwnership.Release(ref samples); NativeOwnership.Release(ref channels); }
        }
        /// <summary>Validates finite authored values without clamping or regenerating missing channels.</summary>
        static bool Valid(PaintSample sample) { return sample.Index >= 0 && Finite(sample.X) && Finite(sample.Y) && Finite(sample.Pressure) && Finite(sample.Time) && Finite(sample.Altitude) && Finite(sample.Azimuth) && sample.Pressure >= 0 && sample.Pressure <= 1; }
        /// <summary>Rejects IEEE infinities and NaN while preserving subnormals and signed zero.</summary>
        static bool Finite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }
        /// <summary>Writes binary64 bits in little endian, independent of host endian or configurable real precision.</summary>
        static void WriteDouble([NativeNoEscape] byte[] bytes, int offset, double value) {
            ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
            PaintStoreBinary.Write32(bytes, offset, (uint)bits); PaintStoreBinary.Write32(bytes, offset + 4, (uint)(bits >> 32));
        }
        /// <summary>Restores binary64 directly from exact wire bits without numeric conversion.</summary>
        static double ReadDouble([NativeNoEscape] byte[] bytes, int offset) {
            ulong bits = PaintStoreBinary.Read32(bytes, offset) | ((ulong)PaintStoreBinary.Read32(bytes, offset + 4) << 32);
            return BitConverter.Int64BitsToDouble(unchecked((long)bits));
        }
        /// <summary>Releases resident samples only; resource owners and persistent history remain independent.</summary>
        public void Dispose() { NativeOwnership.Release(ref Samples); NativeOwnership.Release(ref Channels); }
        /// <summary>Rejects access after the arrays have been released.</summary>
        void CheckAlive() { if (Samples == null) throw new ObjectDisposedException(nameof(PaintSampleBlock)); }
    }
}
