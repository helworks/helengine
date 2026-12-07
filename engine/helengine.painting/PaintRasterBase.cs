namespace helengine.painting {
    /// <summary>Owned lease of an immutable top-origin, premultiplied RGBA8 paint-only checkpoint.</summary>
    public sealed class PaintRasterBase : IDisposable {
        /// <summary>Shared storage released explicitly by the final lease, never by a borrowed field destructor.</summary>
        PaintRasterStorage Data;
        /// <summary>Exact original target width; restoration never resamples pixels.</summary>
        public int Width{get;}
        /// <summary>Exact original target height.</summary>
        public int Height{get;}
        /// <summary>Validated packed byte count.</summary>
        public int ByteCount{get{return Width*Height*4;}}
        /// <summary>Copies a bounded raster at the native paint target resolution.</summary>
        public PaintRasterBase(int width,int height,[NativeNoEscape] byte[] pixels){
            if(width<1||height<1||width>8192||height>8192||(long)width*height>24000000||pixels==null||pixels.Length!=(long)width*height*4)throw new ArgumentException("Invalid paint raster dimensions");
            Width=width;Height=height;Data=new PaintRasterStorage(pixels);
        }
        /// <summary>Retains already immutable storage without copying a full face for every stroke snapshot.</summary>
        PaintRasterBase(int width,int height,[NativeRetainsBorrow] PaintRasterStorage data){Width=width;Height=height;Data=data;Data.References++;}
        /// <summary>Returns an independent owned lease of identical immutable pixels.</summary>
        [NativeOwnedReturn] public PaintRasterBase Retain(){CheckAlive();return new PaintRasterBase(Width,Height,Data);}
        /// <summary>Reads one byte without exposing mutable storage to document consumers.</summary>
        public byte GetByte(int index){CheckAlive();return Data.Pixels[index];}
        /// <summary>Copies packed rows into caller-owned storage without allocating per pixel.</summary>
        public void CopyTo([NativeNoEscape] byte[] output,int offset){CheckAlive();Array.Copy(Data.Pixels,0,output,offset,ByteCount);}
        /// <summary>Restores exact pixels through the generic native upload contract.</summary>
        public void Restore([NativeNoEscape] IPaintSurfaceBackend backend,long revision){CheckAlive();backend.RestoreRaster(Data.Pixels,Width,Height,revision);}
        /// <summary>Retires this lease exactly once and deletes shared storage only after its last owner.</summary>
        public void Dispose(){if(Data==null)return;Data.References--;if(Data.References==0){NativeOwnership.DisposeAndRelease(ref Data);}else{Data=null;}}
        /// <summary>Rejects reads through a disposed lease.</summary>
        void CheckAlive(){if(Data==null)throw new ObjectDisposedException("PaintRasterBase");}
    }
}
