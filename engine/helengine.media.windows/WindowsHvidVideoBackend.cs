using System.Numerics;
namespace helengine.media.windows;
/// <summary>Connects HVID reference decode to the shared scene player using actual PCM-device consumption as its clock.</summary>
public sealed class WindowsHvidVideoBackend : IVideoBackend,IDisposable {
    /// <summary>Authorized desktop content root used by scene video paths.</summary>
    readonly string Root;
    /// <summary>Borrowed graphics device used by returned fullscreen textures.</summary>
    readonly Device Device;
    /// <summary>Owned PCM sink; tests inject a deterministic silent sink.</summary>
    readonly IAudioOutput Output;
    /// <summary>Reference MDEC decoder executable.</summary>
    readonly string Executable;
    /// <summary>Serializes source-audio reads with source replacement and disposal.</summary>
    readonly object AudioGate=new();
    /// <summary>Cancellation reaches callbacks before source teardown.</summary>
    readonly CancellationTokenSource Cancellation=new();
    /// <summary>Independent picture cursor; MDEC group decode cannot block audio packet reads.</summary>
    HvidMediaSource Picture;
    /// <summary>Independent PCM cursor over an immutable lease of the same HVID bytes.</summary>
    HvidMediaSource Audio;
    /// <summary>Verified metadata used for exact duration and telemetry calculations.</summary>
    HvidFile Metadata;
    /// <summary>One backend-owned picture retained until replaced or closed.</summary>
    MediaVideoFrame HeldFrame;
    /// <summary>First source sample represented by the current output generation.</summary>
    long FirstSample;
    /// <summary>Current output generation; stale callbacks return no data.</summary>
    long Generation;
    /// <summary>Linear gain applied to newly requested PCM blocks.</summary>
    volatile float Volume=1;
    /// <summary>Whether natural completion restarts from sample zero.</summary>
    bool Loop;
    /// <summary>Audio-thread failure published for explicit engine-thread reporting.</summary>
    string AudioError;
    /// <summary>Prevents access after deterministic cleanup.</summary>
    bool Disposed;
    /// <summary>Composes existing decoder and audio contracts without adding dependencies to Core.</summary>
    public WindowsHvidVideoBackend(string contentRoot,Device device,IAudioOutput output,string ffmpegExecutable="ffmpeg") {
        Root=Path.GetFullPath(contentRoot);if(!Directory.Exists(Root)) {throw new DirectoryNotFoundException(Root);}
        Device=device ?? throw new ArgumentNullException(nameof(device));Output=output ?? throw new ArgumentNullException(nameof(output));Executable=ffmpegExecutable;
    }
    /// <summary>Latest observable scene playback lifecycle.</summary>
    public VideoPlaybackState State {get;private set;}=VideoPlaybackState.Closed;
    /// <summary>Actual PCM consumption position, clamped to valid stream samples.</summary>
    public float CurrentTime => Metadata==null?0:Math.Min(Metadata.DurationSamples,FirstSample+Output.ConsumedSampleFrames)/22050f;
    /// <summary>Source duration on its exact 22050 Hz audio clock.</summary>
    public float Duration => Metadata==null?0:Metadata.DurationSamples/22050f;
    /// <summary>Explicit failure details, empty during successful playback.</summary>
    public string Error {get;private set;}="";
    /// <summary>Stable backend-owned metrics exposed through the common player.</summary>
    public VideoPlaybackTelemetry Telemetry {get;}=new();
    /// <summary>Borrowed current picture; the scene presenter must not dispose it.</summary>
    public MediaVideoFrame CurrentFrame => State is VideoPlaybackState.Playing or VideoPlaybackState.Paused or VideoPlaybackState.Finished?HeldFrame:null;
    /// <summary>Authored display aspect numerator for fullscreen fitting.</summary>
    public uint DisplayAspectNumerator => Metadata?.DisplayAspectNumerator ?? 1;
    /// <summary>Authored display aspect denominator for fullscreen fitting.</summary>
    public uint DisplayAspectDenominator => Metadata?.DisplayAspectDenominator ?? 1;
    /// <summary>Resolves portable scene names and opens independent immutable picture and audio leases.</summary>
    public void Open(string path) {
        ObjectDisposedException.ThrowIf(Disposed,this);Output.Pause();ReleaseSources();Error="";AudioError=null;State=VideoPlaybackState.Closed;
        try {
            string resolved=ResolvePath(Root,path);using(var stream=File.OpenRead(resolved)) {Metadata=new(stream);}
            Picture=OpenSource(resolved);lock(AudioGate) {Audio=OpenSource(resolved);}
            Telemetry.CurrentFrame=-1;Telemetry.DroppedFrames=0;Telemetry.AudioUnderruns=-1;
            FirstSample=0;PresentAt(0);ResetOutput(0);State=VideoPlaybackState.Ready;
        } catch(Exception error) {Fault(error.Message);}
    }
    /// <summary>Starts ready or stopped content, rewinding natural completion before restarting.</summary>
    public void Play() {
        ObjectDisposedException.ThrowIf(Disposed,this);if(Picture==null || State==VideoPlaybackState.Faulted) {return;}
        try {if(State==VideoPlaybackState.Finished) {ResetOutput(0);PresentAt(0);}Output.Play();State=VideoPlaybackState.Playing;}catch(Exception error) {Fault(error.Message);}
    }
    /// <summary>Freezes actual audio consumption and leaves the current picture visible.</summary>
    public void Pause() {if(State!=VideoPlaybackState.Playing) {return;}Output.Pause();State=VideoPlaybackState.Paused;}
    /// <summary>Continues a paused generation without replaying previously consumed samples.</summary>
    public void Resume() {if(State==VideoPlaybackState.Paused) {Play();}}
    /// <summary>Stops hardware consumption, flushes queued PCM and rewinds without natural completion.</summary>
    public void Stop() {
        if(Disposed || Picture==null || State==VideoPlaybackState.Faulted) {return;}
        try {Output.Pause();ResetOutput(0);State=VideoPlaybackState.Stopped;}catch(Exception error) {Fault(error.Message);}
    }
    /// <summary>Flushes stale queued samples and seeks both independent source cursors while preserving pause or play.</summary>
    public void Seek(float seconds) {
        if(!float.IsFinite(seconds) || seconds<0) {throw new ArgumentOutOfRangeException(nameof(seconds));}
        ObjectDisposedException.ThrowIf(Disposed,this);if(Metadata==null || State==VideoPlaybackState.Faulted) {return;}
        bool playing=State==VideoPlaybackState.Playing;VideoPlaybackState previous=State;
        try {Output.Pause();long sample=(long)Math.Min(Metadata.DurationSamples,Math.Ceiling((double)seconds*22050));ResetOutput(sample);PresentAt(sample);State=previous;if(playing) {Output.Play();}}
        catch(Exception error) {Fault(error.Message);}
    }
    /// <summary>Controls whether audio-clock completion restarts instead of reporting Finished.</summary>
    public void SetLoop(bool loop) {Loop=loop;}
    /// <summary>Sets validated linear PCM gain without creating another output device.</summary>
    public void SetVolume(float volume) {if(!float.IsFinite(volume) || volume<0 || volume>1) {throw new ArgumentOutOfRangeException(nameof(volume));}Volume=volume;}
    /// <summary>Updates the fullscreen picture against consumed PCM and publishes callback failures explicitly.</summary>
    public void Update() {
        if(Disposed || Metadata==null || State!=VideoPlaybackState.Playing) {return;}
        string audioError=Interlocked.Exchange(ref AudioError,null);if(audioError!=null) {Fault(audioError);return;}
        try {
            long sample=Math.Min(Metadata.DurationSamples,FirstSample+Output.ConsumedSampleFrames);
            if(sample>=Metadata.DurationSamples) {
                if(Loop) {ResetOutput(0);PresentAt(0);Output.Play();}
                else {PresentAt(Metadata.DurationSamples-1);Output.Pause();State=VideoPlaybackState.Finished;}
            } else {PresentAt(sample);}
        } catch(Exception error) {Fault(error.Message);}
    }
    /// <summary>Cancels audio pulls before releasing output, independent sources and the retained picture.</summary>
    public void Dispose() {if(Disposed) {return;}Disposed=true;Cancellation.Cancel();Output.Dispose();ReleaseSources();Cancellation.Dispose();}
    /// <summary>Enables the optional reference backend only when the input assets contain HVID media, regardless of reported runtime platform.</summary>
    public static bool HasHvidAssets(string contentRoot) {
        string root=Path.GetFullPath(contentRoot),assets=Path.Combine(root,"assets");if(!Directory.Exists(assets)) {return false;}
        var options=new EnumerationOptions {RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false,MatchCasing=MatchCasing.CaseInsensitive};
        return Directory.EnumerateFiles(assets,"*.hvid",options).Any();
    }
    /// <summary>Maps portable ISO 8.3 names and variants to authored HVID assets while enforcing the content root.</summary>
    public static string ResolvePath(string root,string path) {
        if(string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(':')) {throw new InvalidDataException("Video requires a content-root-relative path.");}
        string relative=path.Replace('\\','/');
        var alias=System.Text.RegularExpressions.Regex.Match(relative,@"^([A-Za-z0-9_]{1,8})\.([A-Za-z0-9_]{1,3})$",System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if(alias.Success) {
            string variant=alias.Groups[2].Value.ToLowerInvariant();
            relative=Path.Combine("assets","videos","ps1",alias.Groups[1].Value+(variant=="hvd"?"":"."+variant)+".hvid");
        }
        string fullRoot=Path.GetFullPath(root),resolved=Path.GetFullPath(Path.Combine(fullRoot,relative));
        if(!resolved.StartsWith(fullRoot.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) {throw new InvalidDataException("Video path escaped the content root.");}
        CheckReparsePoints(fullRoot,resolved);return resolved;
    }
    /// <summary>Rejects symlink or junction traversal through existing path components, including the authorized root itself.</summary>
    static void CheckReparsePoints(string root,string path) {
        string current=path;
        while(current!=null) {
            if(File.Exists(current) || Directory.Exists(current)) {if((System.IO.File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0) {throw new InvalidDataException("Video path cannot traverse a reparse point.");}}
            if(string.Equals(current,root,StringComparison.OrdinalIgnoreCase)) {break;}current=Path.GetDirectoryName(current);
        }
    }
    /// <summary>Creates a fresh immutable cursor with metadata checked against the shared validated header.</summary>
    HvidMediaSource OpenSource(string path) {
        var file=new OwnedMediaFile(path,new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read));
        try {return new(file,new MediaReference {Width=Metadata.Width,Height=Metadata.Height},Device,Executable);}catch {file.Dispose();throw;}
    }
    /// <summary>Publishes the new seek generation before resetting the existing bounded output sink.</summary>
    void ResetOutput(long sample) {
        long generation;lock(AudioGate) {FirstSample=sample;generation=++Generation;}
        Output.Reset(new(22050,2),generation,ReadAudio,Cancellation.Token);
    }
    /// <summary>Reads only valid source samples; callback failures become visible Faulted state on the engine update thread.</summary>
    AudioBlock ReadAudio(long offset,int count,long generation) {
        lock(AudioGate) {
            var format=new AudioFormat(22050,2);
            if(Disposed || Cancellation.IsCancellationRequested || generation!=Generation || Audio==null) {return new(0,[],format,true);}
            try {
                long start=checked(FirstSample+offset);int available=(int)Math.Min(count,Math.Max(0,Metadata.DurationSamples-start));
                var block=Audio.ReadAudio(start,available,format);float[] samples=block.Samples.ToArray();float gain=Volume;
                for(int i=0;i<samples.Length;i++) {samples[i]*=gain;}return new(start,samples,format,block.IsSilence || gain==0);
            } catch(Exception error) {Interlocked.Exchange(ref AudioError,error.Message);return new(0,[],format,true);}
        }
    }
    /// <summary>Reuses the held interval until the audio clock reaches a different frame.</summary>
    void PresentAt(long sample) {
        long position=Math.Min(sample,Metadata.DurationSamples-1);var time=new MediaTime(position,22050);
        if(HeldFrame!=null && MediaTime.InInterval(time,HeldFrame.Timestamp,HeldFrame.Timestamp+HeldFrame.Duration)) {return;}
        var watch=System.Diagnostics.Stopwatch.StartNew();MediaVideoFrame next=Picture.ReadVideoFrame(time);watch.Stop();
        long pts=checked((long)((BigInteger)next.Timestamp.Numerator*22050/next.Timestamp.Denominator));
        int frame=checked((int)((((BigInteger)pts+1)*Metadata.FpsNumerator-1)/((BigInteger)22050*Metadata.FpsDenominator)));
        if(Telemetry.CurrentFrame>=0 && frame>Telemetry.CurrentFrame+1) {Telemetry.DroppedFrames+=frame-Telemetry.CurrentFrame-1;}
        HeldFrame?.Dispose();HeldFrame=next;Telemetry.CurrentFrame=frame;Telemetry.DecodeMilliseconds=(float)watch.Elapsed.TotalMilliseconds;Telemetry.AvDriftMilliseconds=(float)(next.Timestamp.ToSeconds()*1000-position*1000d/22050);
    }
    /// <summary>Stops audible work and records the complete visible failure instead of concealing decoder errors.</summary>
    void Fault(string message) {Output.Pause();Error=message;State=VideoPlaybackState.Faulted;}
    /// <summary>Releases sources after audio callbacks are stopped, preserving immutable file ownership.</summary>
    void ReleaseSources() {HeldFrame?.Dispose();HeldFrame=null;Picture?.Dispose();Picture=null;lock(AudioGate) {Audio?.Dispose();Audio=null;Metadata=null;Generation++;}FirstSample=0;}
}
