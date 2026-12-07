using helengine.painting;
namespace helengine {
    /// <summary>Incrementally renders an irreversible prefix on a separate surface and reads exact pixels in bounded tiles.</summary>
    public sealed class PaintCheckpointOperation : IDisposable {
        /// <summary>Borrowed host readback provider; all work stays on its owner thread.</summary>
        readonly RenderManager2D Renderer;
        /// <summary>Owned immutable prefix captured before subsequent live input.</summary>
        [NativeOwnedMember] PaintSnapshot Prefix;
        /// <summary>Owned independent raster surface; never binds as live artwork.</summary>
        [NativeOwnedMember] IPaintSurface Surface;
        /// <summary>Owned immutable exact completed scratch revision.</summary>
        [NativeOwnedMember] IPaintSurfaceSnapshot Snapshot;
        /// <summary>Owned bounded asynchronous readback operation.</summary>
        [NativeOwnedMember] ITextureReadbackOperation Reading;
        /// <summary>Owned current record and incremental sampler, released between records.</summary>
        [NativeOwnedMember] PaintStrokeRecord Stroke;
        /// <summary>Owned captured brush for the current record.</summary>
        [NativeOwnedMember] PaintBrushDefinition Brush;
        /// <summary>Owned interpolation state continuing across frame slices.</summary>
        [NativeOwnedMember] PaintStrokeSampler Sampler;
        /// <summary>Owned packed checkpoint destination, unpublished until all tiles complete.</summary>
        [NativeOwnedMember] byte[] Pixels;
        /// <summary>Owned completed immutable raster lease.</summary>
        [NativeOwnedMember] PaintRasterBase Result;
        /// <summary>Exact dimensions of the source paint surface.</summary>
        readonly int Width,Height;
        /// <summary>Bounded replay/readback cursors.</summary>
        int StrokeIndex,SampleIndex,X,Y;
        /// <summary>Number of original source records this checkpoint can replace.</summary>
        public int PrefixCount{get;}
        /// <summary>Last source prefix token; used to reject stale publication.</summary>
        public long PrefixToken{get;}
        /// <summary>True only after every tile was read successfully.</summary>
        public bool IsComplete{get{return Result!=null;}}
        /// <summary>Captures source data and allocates a separate provider with identical resolution and clipping.</summary>
        public PaintCheckpointOperation([NativeNoEscape] PaintSession session,[NativeNoEscape] PaintSurfaceService surfaces,[NativeRetainsBorrow] RenderManager2D renderer,[NativeNoEscape] PaintCanvasDescriptor canvas,[NativeNoEscape] float[] clip){
            if(renderer==null||session==null||session.CheckpointPrefixCount<1)throw new ArgumentException("Checkpoint requires irreversible content and readback");
            Renderer=renderer;Width=canvas.PixelWidth;Height=canvas.PixelHeight;PrefixCount=session.CheckpointPrefixCount;PrefixToken=session.CheckpointPrefixToken;
            try{Prefix=session.CaptureCheckpointPrefix();Surface=surfaces.Create(canvas,clip);PaintRasterBase raster=Prefix.GetRaster();try{if(raster==null)Surface.Backend.Reset(0);else raster.Restore(Surface.Backend,0);}finally{NativeOwnership.DisposeAndRelease(ref raster);}}
            catch{Dispose();throw;}
        }
        /// <summary>Advances at most 128 input samples or one 128x128 readback tile; no GPU waits.</summary>
        public void Advance(){
            if(IsComplete)return;
            if(StrokeIndex<Prefix.StrokeCount){
                if(Stroke==null){Stroke=Prefix.GetStroke(StrokeIndex);NativeOwnership.Release(ref Brush);NativeOwnership.DisposeAndRelease(ref Sampler);Brush=Stroke.GetBrush();Sampler=new PaintStrokeSampler(Brush);SampleIndex=0;}
                int budget=128;
                while(budget-->0&&SampleIndex<Stroke.SampleCount){PaintStamp[] marks=Sampler.Append(Stroke.GetSample(SampleIndex++));try{Surface.Backend.Append(marks,marks.Length,Brush.Eraser?PaintBlendMode.Erase:PaintBlendMode.Paint,0);}finally{NativeOwnership.Release(ref marks);}}
                long ticket=Surface.Backend.Submit();if(ticket!=0)Surface.Backend.ReleaseSubmission(ticket);
                if(SampleIndex==Stroke.SampleCount){NativeOwnership.DisposeAndRelease(ref Sampler);NativeOwnership.Release(ref Brush);NativeOwnership.DisposeAndRelease(ref Stroke);StrokeIndex++;}return;
            }
            if(Snapshot==null){Snapshot=Surface.AcquireSnapshot(0,false);return;}
            if(Snapshot.Status==PaintSubmissionStatus.Pending)return;
            if(Snapshot.Status==PaintSubmissionStatus.Failed)throw new InvalidOperationException("Checkpoint GPU copy failed");
            if(Pixels==null)Pixels=new byte[Width*Height*4];
            if(Reading!=null){
                Reading.Advance();if(Reading.Status==TextureReadbackStatus.Pending)return;
                if(Reading.Status!=TextureReadbackStatus.Succeeded||!Reading.IsPremultipliedAlpha)throw new InvalidOperationException("Checkpoint readback failed: "+Reading.ErrorMessage);
                byte[] bytes=Reading.Pixels;int w=Reading.Width,h=Reading.Height;
                if(bytes==null||bytes.Length!=w*h*4)throw new InvalidOperationException("Incomplete checkpoint readback");
                for(int row=0;row<h;row++)Array.Copy(bytes,row*w*4,Pixels,((Y+row)*Width+X)*4,w*4);
                NativeOwnership.DisposeAndRelease(ref Reading);X+=w;if(X==Width){X=0;Y+=h;}
                if(Y==Height){NativeOwnership.DisposeAndRelease(ref Result);Result=new PaintRasterBase(Width,Height,Pixels);NativeOwnership.Release(ref Pixels);return;}
            }
            Reading=Renderer.ReadTextureRegionAsync(Snapshot.Texture,X,Y,Math.Min(128,Width-X),Math.Min(128,Height-Y));
        }
        /// <summary>Returns an owned immutable raster after successful completion.</summary>
        [NativeOwnedReturn] public PaintRasterBase GetRaster(){if(Result==null)throw new InvalidOperationException("Checkpoint is incomplete");return Result.Retain();}
        /// <summary>Cancels pending readback and retires scratch resources without touching original strokes.</summary>
        public void Dispose(){if(Reading!=null)Reading.Cancel();NativeOwnership.DisposeAndRelease(ref Reading);NativeOwnership.DisposeAndRelease(ref Snapshot);NativeOwnership.DisposeAndRelease(ref Surface);NativeOwnership.DisposeAndRelease(ref Sampler);NativeOwnership.Release(ref Brush);NativeOwnership.DisposeAndRelease(ref Stroke);NativeOwnership.DisposeAndRelease(ref Prefix);NativeOwnership.Release(ref Pixels);NativeOwnership.DisposeAndRelease(ref Result);}
    }
}
