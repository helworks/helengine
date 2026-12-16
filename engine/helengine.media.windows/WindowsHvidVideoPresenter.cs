using helengine.directx11;
namespace helengine.media.windows;
/// <summary>Draws a reference HVID picture into an existing scene back buffer with centered aspect-preserving fullscreen fit.</summary>
public sealed class WindowsHvidVideoPresenter : IDisposable {
    /// <summary>Borrowed rendering device; all presentation executes on its engine render thread.</summary>
    readonly Device Device;
    /// <summary>Existing engine fullscreen point/column-coverage sampling pass.</summary>
    readonly DirectX11MagnifyPass Magnify;
    /// <summary>Bounded intermediate matching the fitted display rectangle and destination pixel format.</summary>
    Texture2D Fitted;
    /// <summary>Render target view for the fitted intermediate.</summary>
    RenderTargetView FittedTarget;
    /// <summary>Creates one reusable GPU presentation pass without a window or audio device.</summary>
    public WindowsHvidVideoPresenter(Device device) {Device=device ?? throw new ArgumentNullException(nameof(device));Magnify=new(device);}
    /// <summary>Replaces the scene image with a fitted video picture; black borders preserve the declared physical aspect.</summary>
    public void Present(MediaVideoFrame frame,uint aspectNumerator,uint aspectDenominator,RenderTargetView target,int width,int height) {
        ArgumentNullException.ThrowIfNull(frame);ArgumentNullException.ThrowIfNull(target);
        if(aspectNumerator==0 || aspectDenominator==0 || width<=0 || height<=0) {throw new ArgumentOutOfRangeException(nameof(width));}
        if(frame.Surface is not DirectX11VideoSurface surface) {throw new InvalidDataException("Windows video presentation requires a DirectX11 surface.");}
        int fittedWidth=width,fittedHeight=height;
        if((ulong)width*aspectDenominator>(ulong)height*aspectNumerator) {fittedWidth=Math.Max(1,(int)((ulong)height*aspectNumerator/aspectDenominator));}
        else {fittedHeight=Math.Max(1,(int)((ulong)width*aspectDenominator/aspectNumerator));}
        using var resource=target.Resource;using var destination=resource.QueryInterface<Texture2D>();var destinationDescription=destination.Description;
        if(Fitted==null || Fitted.Description.Width!=fittedWidth || Fitted.Description.Height!=fittedHeight || Fitted.Description.Format!=destinationDescription.Format) {
            FittedTarget?.Dispose();Fitted?.Dispose();
            Fitted=new(Device,new Texture2DDescription {Width=fittedWidth,Height=fittedHeight,MipLevels=1,ArraySize=1,Format=destinationDescription.Format,SampleDescription=new(1,0),Usage=ResourceUsage.Default,BindFlags=BindFlags.RenderTarget});FittedTarget=new(Device,Fitted);
        }
        var context=Device.ImmediateContext;context.ClearRenderTargetView(target,new(0,0,0,1));
        using var view=new ShaderResourceView(Device,surface.Texture);Magnify.Execute(context,view,surface.Width,surface.Height,FittedTarget,fittedWidth,fittedHeight);
        context.OutputMerger.SetRenderTargets((DepthStencilView)null,(RenderTargetView)null);
        context.CopySubresourceRegion(Fitted,0,null,destination,0,(width-fittedWidth)/2,(height-fittedHeight)/2,0);
    }
    /// <summary>Releases the fitted intermediate and reusable fullscreen sampling resources.</summary>
    public void Dispose() {FittedTarget?.Dispose();Fitted?.Dispose();Magnify.Dispose();}
}
