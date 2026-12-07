using System.Diagnostics;
namespace helengine.media.linux;
/// <summary>Owns one deadline-bounded decoder child, its output pipe and bounded diagnostic drain.</summary>
sealed class FfmpegDecodeProcess : IDisposable {
    /// <summary>Maximum synchronous cleanup wait for either child reaping or diagnostic-drain completion.</summary>
    const int MaximumCleanupMilliseconds=2000;
    /// <summary>Only the child created by this operation may be terminated.</summary>
    readonly Process Child;
    /// <summary>Retains the final sixteen KiB of stderr while continuously draining it.</summary>
    readonly BoundedProcessDiagnostics Errors=new();
    /// <summary>Completes when redirected stderr reaches EOF.</summary>
    readonly Task ErrorDrain;
    /// <summary>Combines caller cancellation, source disposal and an operation deadline.</summary>
    readonly CancellationTokenSource Deadline;
    /// <summary>Stops stderr reads independently of parent exit and the operation deadline.</summary>
    readonly CancellationTokenSource DrainLifetime;
    /// <summary>Terminates the owned process tree when any operation lifetime ends.</summary>
    readonly CancellationTokenRegistration Registration;
    /// <summary>Starts a trusted absolute executable without a shell or any stdin interaction.</summary>
    public FfmpegDecodeProcess(string executable,IEnumerable<string> arguments,CancellationToken token,CancellationToken lifetime,TimeSpan timeout) {
        if(!Path.IsPathFullyQualified(executable) || !File.Exists(executable)) {throw new ArgumentException("An installed trusted executable with an absolute path is required.",nameof(executable));}
        Deadline=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime);Deadline.CancelAfter(timeout);DrainLifetime=new();
        try {
            Deadline.Token.ThrowIfCancellationRequested();var start=new ProcessStartInfo(executable){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
            foreach(string argument in arguments) {start.ArgumentList.Add(argument);}
            Child=Process.Start(start)??throw new IOException("Unable to start the video decoder.");Child.StandardInput.Close();
            ErrorDrain=Errors.DrainAsync(Child.StandardError,DrainLifetime.Token);Registration=Deadline.Token.Register(Kill);
        } catch {DrainLifetime.Dispose();Deadline.Dispose();throw;}
    }
    /// <summary>Cancellation-aware raw output used to read exactly one bounded RGBA frame.</summary>
    public Stream Output=>Child.StandardOutput.BaseStream;
    /// <summary>Combined deadline token used by every pipe read and process wait.</summary>
    public CancellationToken Token=>Deadline.Token;
    /// <summary>Reads a short machine-readable line, rejecting unbounded metadata before retaining it.</summary>
    public async Task<string> ReadLineAsync() {
        var line=new System.Text.StringBuilder();char[] character=new char[1];
        while(await Child.StandardOutput.ReadAsync(character.AsMemory(),Token)>0) {
            if(character[0]=='\n') {return line.ToString().TrimEnd('\r');}
            if(line.Length>=4096) {throw new InvalidDataException("Video metadata row exceeds the memory limit.");}line.Append(character[0]);
        }
        Token.ThrowIfCancellationRequested();return line.Length==0?null:line.ToString();
    }
    /// <summary>Reads one bounded metadata document while draining diagnostics independently.</summary>
    public async Task<string> ReadMetadataAsync() {
        var text=new System.Text.StringBuilder();char[] buffer=new char[1024];int count;
        while((count=await Child.StandardOutput.ReadAsync(buffer.AsMemory(),Token))>0) {
            if(text.Length+count>65536) {throw new InvalidDataException("Video metadata exceeds the memory limit.");}text.Append(buffer,0,count);
        }
        await CompleteAsync();return text.ToString();
    }
    /// <summary>Requires a successfully reaped decoder, preserving cancellation and bounded failure diagnostics.</summary>
    public async Task CompleteAsync() {
        await Child.WaitForExitAsync(Token);await ErrorDrain.WaitAsync(Token);Token.ThrowIfCancellationRequested();
        if(Child.ExitCode!=0) {throw new InvalidDataException("Video decoder failed: "+Errors);}
    }
    /// <summary>Bounds child reaping and independently closes diagnostic pipes, including after the parent has exited.</summary>
    public void Dispose() {
        Registration.Dispose();
        try {
            Kill();if(!Child.WaitForExit(MaximumCleanupMilliseconds)) {throw new TimeoutException("Video decoder did not exit within its cleanup deadline.");}
        } finally {
            try {StopDraining();}finally {Child.Dispose();DrainLifetime.Dispose();Deadline.Dispose();}
        }
    }
    /// <summary>Cancels and closes the owned stderr reader so an inherited writer cannot keep disposal waiting.</summary>
    void StopDraining() {
        DrainLifetime.Cancel();Child.StandardError.Dispose();
        try {ErrorDrain.WaitAsync(TimeSpan.FromMilliseconds(MaximumCleanupMilliseconds)).GetAwaiter().GetResult();}
        catch(OperationCanceledException) when(DrainLifetime.IsCancellationRequested) { }
        catch(IOException) when(DrainLifetime.IsCancellationRequested) { }
        catch(ObjectDisposedException) when(DrainLifetime.IsCancellationRequested) { }
    }
    /// <summary>Terminates only the child tree launched by this decoder operation.</summary>
    void Kill() {try {if(!Child.HasExited) {Child.Kill(true);}}catch(InvalidOperationException) { }}
}
