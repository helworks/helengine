using helengine.media;
namespace helengine.media.windows.tests;
/// <summary>Silent deterministic PCM consumer used to exercise real HVID playback without opening an audio device.</summary>
public sealed class HvidTestAudioOutput : IAudioOutput {
    /// <summary>Installed bounded source reader for the active seek generation.</summary>
    Func<long,int,long,AudioBlock> Reader;
    /// <summary>Active seek identity passed to all simulated callbacks.</summary>
    public long Generation {get;private set;}
    /// <summary>Samples explicitly consumed by the test, excluding unrequested PCM.</summary>
    public long ConsumedSampleFrames {get;private set;}
    /// <summary>Whether the test sink is accepting new simulated consumption.</summary>
    public bool IsPlaying {get;private set;}
    /// <summary>Most recently consumed source block, available for gain and signal assertions.</summary>
    public AudioBlock LastBlock {get;private set;}
    /// <summary>Replaces callbacks and flushes the prior simulated hardware clock.</summary>
    public void Reset(AudioFormat format,long generation,Func<long,int,long,AudioBlock> reader,CancellationToken token) {Reader=reader;Generation=generation;ConsumedSampleFrames=0;IsPlaying=false;}
    /// <summary>Enables deterministic consumption without producing sound.</summary>
    public void Play() {IsPlaying=true;}
    /// <summary>Pauses consumption while retaining the simulated device position.</summary>
    public void Pause() {IsPlaying=false;}
    /// <summary>Consumes actual decoded PCM in bounded blocks as a hardware sink would.</summary>
    public void Advance(int samples) {
        if(!IsPlaying) {return;}
        while(samples>0) {LastBlock=Reader(ConsumedSampleFrames,Math.Min(samples,32768),Generation);ConsumedSampleFrames+=LastBlock.SampleCount;samples-=LastBlock.SampleCount;if(LastBlock.SampleCount==0) {break;}}
    }
    /// <summary>Simulates a delayed callback belonging to an old seek generation.</summary>
    public AudioBlock ReadGeneration(long generation) => Reader(0,16,generation);
    /// <summary>Releases callback references without involving platform audio APIs.</summary>
    public void Dispose() {IsPlaying=false;Reader=null;}
}
