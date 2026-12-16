using System.Buffers.Binary;
using System.Diagnostics;
namespace helengine.media.windows;
/// <summary>Adapts bounded groups of BS v2 packets to FFmpeg's existing STR/MDEC reference decoder.</summary>
static class HvidVideoDecoder {
    /// <summary>Wraps at most fifteen intra frames, decodes once and returns packed RGBA pixels.</summary>
    public static byte[] Decode(HvidFile file,uint first,uint count,string executable) {
        using var input=new MemoryStream();
        for(uint i=0;i<count;i++) {WriteStr(input,file.ReadPacket(first+i).Video,file.Width,file.Height,i);}
        int bytes=checked(file.Width*file.Height*4*(int)count);
        var start=new ProcessStartInfo(executable) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string argument in new[] {"-hide_banner","-loglevel","error","-xerror","-f","psxstr","-i","pipe:0","-an","-frames:v",count.ToString(System.Globalization.CultureInfo.InvariantCulture),"-f","rawvideo","-pix_fmt","rgba","pipe:1"}) {start.ArgumentList.Add(argument);}
        using var process=Process.Start(start) ?? throw new IOException("Unable to start the FFmpeg MDEC reference decoder.");
        try {return Complete(process,input.ToArray(),bytes).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();}
        catch {if(!process.HasExited) {process.Kill(true);process.WaitForExit();}throw;}
    }
    /// <summary>Drains both output pipes while feeding input, avoiding deadlocks on groups larger than pipe buffers.</summary>
    static async Task<byte[]> Complete(Process process,byte[] input,int bytes) {
        Task write=WriteInput(process,input);Task<byte[]> read=ReadBounded(process.StandardOutput.BaseStream,bytes);Task<byte[]> error=ReadBounded(process.StandardError.BaseStream,65536);
        await Task.WhenAll(write,read,error,process.WaitForExitAsync()).ConfigureAwait(false);
        if(process.ExitCode!=0) {throw new InvalidDataException("FFmpeg MDEC decode failed: "+System.Text.Encoding.UTF8.GetString(error.Result));}
        if(read.Result.Length!=bytes) {throw new InvalidDataException("FFmpeg returned an incomplete HVID frame group.");}
        return read.Result;
    }
    /// <summary>Closes the input pipe after the complete in-memory STR stream.</summary>
    static async Task WriteInput(Process process,byte[] bytes) {await process.StandardInput.BaseStream.WriteAsync(bytes).ConfigureAwait(false);process.StandardInput.Close();}
    /// <summary>Limits decoder output to the known frame budget and bounds diagnostics independently.</summary>
    static async Task<byte[]> ReadBounded(Stream stream,int maximum) {
        using var result=new MemoryStream();byte[] buffer=new byte[16384];int count;
        while((count=await stream.ReadAsync(buffer).ConfigureAwait(false))!=0) {if(result.Length+count>maximum) {throw new InvalidDataException("FFmpeg output exceeded its HVID decode budget.");}result.Write(buffer,0,count);}
        return result.ToArray();
    }
    /// <summary>Writes raw CD-XA video sectors solely as an adapter for FFmpeg; HVID itself remains unchanged.</summary>
    static void WriteStr(Stream output,byte[] video,int width,int height,uint frame) {
        int chunks=(video.Length+2015)/2016;
        for(int chunk=0;chunk<chunks;chunk++) {
            byte[] sector=new byte[2352];sector.AsSpan(1,10).Fill(255);sector[15]=2;sector[18]=2;sector[22]=2;
            BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(24),0x80010160);
            BinaryPrimitives.WriteUInt16LittleEndian(sector.AsSpan(28),(ushort)chunk);BinaryPrimitives.WriteUInt16LittleEndian(sector.AsSpan(30),(ushort)chunks);
            BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(32),frame);BinaryPrimitives.WriteUInt32LittleEndian(sector.AsSpan(36),(uint)video.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(sector.AsSpan(40),(ushort)width);BinaryPrimitives.WriteUInt16LittleEndian(sector.AsSpan(42),(ushort)height);
            video.AsSpan(chunk*2016,Math.Min(2016,video.Length-chunk*2016)).CopyTo(sector.AsSpan(56));output.Write(sector);
        }
    }
}
