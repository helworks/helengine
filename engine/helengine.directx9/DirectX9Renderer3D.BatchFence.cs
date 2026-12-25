using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Optional offscreen diagnostics. No query or flush occurs on the ordinary rendering path.</summary>
public partial class DirectX9Renderer3D {
    /// <summary>Owns one D3D9 event query for repeated batches on the renderer's thread.</summary>
    public sealed class BatchFence : IDisposable {
        /// <summary>Device event reports completion of all commands issued before Issue.End.</summary>
        readonly Query Completion;

        /// <summary>Fail explicitly if event queries are unavailable. Do not silently time submissions alone.</summary>
        internal BatchFence(Device device) => Completion=new Query(device,QueryType.Event);

        /// <summary>Wait for the whole preceding batch, including the HUD, without a present or a readback.</summary>
        public void Wait() {
            Completion.Issue(Issue.End);
            long limit=Environment.TickCount64+10000;
            while(true) {
                if(Completion.GetData(out bool done,true)) {
                    if(!done)throw new InvalidOperationException("D3D9 event completed without a signal.");
                    return;
                }
                if(Environment.TickCount64>limit)throw new TimeoutException("D3D9 batch event.");
                Thread.Yield();
            }
        }

        /// <summary>Release the event before releasing the rendering device.</summary>
        public void Dispose() => Completion.Dispose();
    }

    /// <summary>Create a reusable barrier strictly for an initialized renderer with presentation and sample queries off.</summary>
    public BatchFence CreateOffscreenBatchFence() {
        if(Surface==null || Visible || MeasureSamples)
            throw new InvalidOperationException("An offscreen D3D9 device without occlusion sampling is required.");
        return new BatchFence(Surface.Device);
    }
}
