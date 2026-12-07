using System.Security.Cryptography;
using helengine.media;
namespace helengine.media.linux;
/// <summary>Resolves hash-pinned video files beneath an authorized Linux media directory.</summary>
public sealed class LinuxMediaSourceResolver : IMediaSourceResolver {
    /// <summary>Canonical authorized parent directory.</summary>
    readonly string Root;
    /// <summary>Host-selected installed FFmpeg executable.</summary>
    readonly string Ffmpeg;
    /// <summary>Host-selected installed FFprobe executable.</summary>
    readonly string Ffprobe;
    /// <summary>Sources retained solely for deterministic resolver cleanup.</summary>
    readonly List<LinuxVideoMediaSource> Sources=[];
    /// <summary>Serializes resolver construction and cleanup.</summary>
    readonly object Gate=new();
    /// <summary>Prevents opening sources after resolver teardown.</summary>
    bool Disposed;
    /// <summary>Accepts explicit trusted tool paths; never downloads codecs or invokes a shell.</summary>
    public LinuxMediaSourceResolver(string root,string ffmpegExecutable="/usr/bin/ffmpeg",string ffprobeExecutable="/usr/bin/ffprobe") {
        if(!OperatingSystem.IsLinux()) {throw new PlatformNotSupportedException("The Linux media resolver requires Linux.");}
        Root=Path.GetFullPath(root);if(!Directory.Exists(Root)) {throw new DirectoryNotFoundException(Root);}Ffmpeg=ffmpegExecutable;Ffprobe=ffprobeExecutable;
    }
    /// <summary>Verifies pinned ownership and bytes before opening an independent source cursor.</summary>
    public IMediaSource Open(MediaReference reference)=>Open(reference,CancellationToken.None);
    /// <summary>Propagates caller cancellation through hashing and stream inspection.</summary>
    public LinuxVideoMediaSource Open(MediaReference reference,CancellationToken token) {
        lock(Gate) {
            ObjectDisposedException.ThrowIf(Disposed,this);ArgumentNullException.ThrowIfNull(reference);token.ThrowIfCancellationRequested();
            if(reference.Kind!="video" || string.IsNullOrWhiteSpace(reference.Path) || Path.IsPathRooted(reference.Path)) {throw new InvalidDataException("Linux media requires an owned relative video path.");}
            string path=Path.GetFullPath(Path.Combine(Root,reference.Path));if(!path.StartsWith(Root.TrimEnd('/')+"/",StringComparison.Ordinal)) {throw new InvalidDataException("Media path escaped the authorized root.");}
            CheckSymlinks(path);var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            try {
                string hash=Convert.ToHexString(SHA256.HashDataAsync(file,token).GetAwaiter().GetResult());
                if(!string.Equals(hash,reference.Sha256,StringComparison.OrdinalIgnoreCase)) {throw new InvalidDataException("Media bytes changed since the source was pinned.");}file.Position=0;
                string descriptor="/proc/"+Environment.ProcessId+"/fd/"+file.SafeFileHandle.DangerousGetHandle().ToInt64();var info=FfmpegVideoProbe.Probe(descriptor,Ffprobe,token);
                if(info.Width!=reference.Width || info.Height!=reference.Height) {throw new InvalidDataException("Video dimensions do not match the pinned source.");}
                var source=new LinuxVideoMediaSource(file,descriptor,info,Ffmpeg,Ffprobe);Sources.Add(source);return source;
            } catch {file.Dispose();throw;}
        }
    }
    /// <summary>Releases all independently owned cursors, including their active decoder children.</summary>
    public void Dispose() {lock(Gate) {if(Disposed) {return;}Disposed=true;foreach(var source in Sources) {source.Dispose();}Sources.Clear();}}
    /// <summary>Rejects symlinks through the file and every ancestor, including the authorized directory itself.</summary>
    static void CheckSymlinks(string path) {
        for(string current=path;current!=null;current=Path.GetDirectoryName(current)) {if((System.IO.File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0) {throw new InvalidDataException("Media path cannot traverse a symbolic link.");}}
    }
}
