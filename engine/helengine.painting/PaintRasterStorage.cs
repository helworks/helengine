namespace helengine.painting {
    /// <summary>Reference-counted immutable premultiplied RGBA8 storage shared by snapshot leases on the owner thread.</summary>
    public sealed class PaintRasterStorage : IDisposable {
        /// <summary>Owned immutable bytes; only the raster lease reads these bytes.</summary>
        [NativeOwnedMember] public byte[] Pixels;
        /// <summary>Number of live raster leases, updated only on the painting owner thread.</summary>
        public int References=1;
        /// <summary>Copies external pixels once so caller mutation cannot change canonical artwork.</summary>
        public PaintRasterStorage([NativeNoEscape] byte[] pixels){Pixels=new byte[pixels.Length];Array.Copy(pixels,Pixels,pixels.Length);}
        /// <summary>Releases pixels after the final lease is retired.</summary>
        public void Dispose(){NativeOwnership.Release(ref Pixels);}
    }
}
