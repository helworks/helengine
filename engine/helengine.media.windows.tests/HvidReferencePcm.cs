using System.Buffers.Binary;
using System.Diagnostics;
namespace helengine.media.windows.tests;
/// <summary>Independent FFmpeg PSX-ADPCM reference decode; tests do not depend on previously generated WAV files.</summary>
public static class HvidReferencePcm {
    /// <summary>Wraps the fixture's unchanged SPU bytes in VAG and decodes them with FFmpeg's separate native audio implementation.</summary>
    public static short[] Read(string path) {
        using var file=File.OpenRead(path);byte[] header=new byte[96];file.ReadExactly(header);uint frames=BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(48));int duration=checked((int)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(52)));
        using var audio=new MemoryStream();long offset=2048;
        for(uint frame=0;frame<frames;frame++) {file.Position=offset;byte[] packet=new byte[32];file.ReadExactly(packet);int bytes=checked((int)BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)));byte[] data=new byte[bytes];file.ReadExactly(data);audio.Write(data);offset+=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(24));}
        byte[] vag=new byte[checked((int)audio.Length+48)];"VAGp"u8.CopyTo(vag);BinaryPrimitives.WriteUInt32BigEndian(vag.AsSpan(4),32);BinaryPrimitives.WriteUInt32BigEndian(vag.AsSpan(12),(uint)audio.Length);BinaryPrimitives.WriteUInt32BigEndian(vag.AsSpan(16),22050);audio.GetBuffer().AsSpan(0,(int)audio.Length).CopyTo(vag.AsSpan(48));
        var start=new ProcessStartInfo(Environment.GetEnvironmentVariable("FFMPEG") ?? "ffmpeg") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string argument in new[] {"-v","error","-f","vag","-i","pipe:0","-f","s16le","pipe:1"}) {start.ArgumentList.Add(argument);}
        using var process=Process.Start(start) ?? throw new IOException("Unable to start the independent PSX ADPCM reference decoder.");
        try {
            byte[] raw=Complete(process,vag,checked((int)audio.Length/16*28*2)).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            if(raw.Length<duration*2) {throw new InvalidDataException("Independent PSX audio reference was truncated.");}
            short[] samples=new short[duration];for(int i=0;i<duration;i++) {samples[i]=BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan(i*2));}return samples;
        } catch {if(!process.HasExited) {process.Kill(true);process.WaitForExit();}throw;}
    }
    /// <summary>Feeds and drains independent subprocess pipes concurrently while enforcing the decoded-byte budget.</summary>
    static async Task<byte[]> Complete(Process process,byte[] input,int maximum) {
        Task write=Write(process,input);Task<byte[]> read=ReadBounded(process.StandardOutput.BaseStream,maximum);Task<string> errors=process.StandardError.ReadToEndAsync();
        await Task.WhenAll(write,read,errors,process.WaitForExitAsync());if(process.ExitCode!=0) {throw new InvalidDataException(errors.Result);}return read.Result;
    }
    /// <summary>Closes the complete reference stream so the decoder receives EOF.</summary>
    static async Task Write(Process process,byte[] input) {await process.StandardInput.BaseStream.WriteAsync(input);process.StandardInput.Close();}
    /// <summary>Rejects output larger than complete ADPCM block expansion permits.</summary>
    static async Task<byte[]> ReadBounded(Stream source,int maximum) {using var output=new MemoryStream();byte[] buffer=new byte[16384];int count;while((count=await source.ReadAsync(buffer))!=0) {if(output.Length+count>maximum) {throw new InvalidDataException("Reference PCM exceeded the fixture budget.");}output.Write(buffer,0,count);}return output.ToArray();}
}
