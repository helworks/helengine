using System.Diagnostics;
using System.Reflection;
namespace helengine.media.linux.tests;
/// <summary>Uses real exited helper parents and inherited stderr pipes to verify bounded decoder cleanup.</summary>
public sealed class FfmpegDecodeProcessLifecycleTests {
    /// <summary>Fixed directory holding only helper scripts and explicitly owned PID receipts.</summary>
    const string Scratch="/tmp/heldota-implementation/linux-video/fixtures/inherited-stderr";
    /// <summary>An exited helper cannot evade the operation deadline by leaving stderr open in a descendant.</summary>
    [LinuxFact] public async Task ExitedParentWithInheritedStderrHonorsDeadline() {
        string script=CreateScript("deadline");using var process=CreateProcess(script,TimeSpan.FromMilliseconds(500));
        Task<string> pending=ReadMetadataAsync(process);
        try {
            int parent=await ReadPidAsync("deadline","parent");int descendant=await ReadPidAsync("deadline","descendant");await WaitForExitAsync(parent);AssertRunning(descendant);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>await pending.WaitAsync(TimeSpan.FromSeconds(3)));
        } finally {KillDescendant("deadline");try {await pending.WaitAsync(TimeSpan.FromSeconds(3));}catch(OperationCanceledException) { }}
    }
    /// <summary>Disposal closes its inherited diagnostic pipe even when the owned parent has already exited.</summary>
    [LinuxFact] public async Task ExitedParentWithInheritedStderrDoesNotBlockDisposal() {
        string script=CreateScript("disposal");var process=CreateProcess(script,TimeSpan.FromSeconds(30));Task disposal=null;
        try {
            int parent=await ReadPidAsync("disposal","parent");int descendant=await ReadPidAsync("disposal","descendant");await WaitForExitAsync(parent);AssertRunning(descendant);
            disposal=Task.Run(process.Dispose);await disposal.WaitAsync(TimeSpan.FromSeconds(3));
        } finally {KillDescendant("disposal");if(disposal!=null) {await disposal.WaitAsync(TimeSpan.FromSeconds(3));}else {process.Dispose();}}
    }
    /// <summary>Constructs the internal resource owner through its real process-launch boundary with a short test deadline.</summary>
    static IDisposable CreateProcess(string executable,TimeSpan timeout) {
        Type type=typeof(helengine.media.linux.FfmpegCompositionEncoder).Assembly.GetType("helengine.media.linux.FfmpegDecodeProcess",true);
        return (IDisposable)Activator.CreateInstance(type,[executable,Array.Empty<string>(),CancellationToken.None,CancellationToken.None,timeout]);
    }
    /// <summary>Invokes actual bounded metadata reading rather than replacing any process or pipe behavior.</summary>
    static Task<string> ReadMetadataAsync(IDisposable process)=>(Task<string>)process.GetType().GetMethod("ReadMetadataAsync",BindingFlags.Instance|BindingFlags.Public).Invoke(process,null);
    /// <summary>Creates an exited shell parent whose explicitly recorded sleeper retains stderr but not stdout.</summary>
    static string CreateScript(string name) {
        Directory.CreateDirectory(Scratch);File.Delete(PidPath(name,"parent"));File.Delete(PidPath(name,"descendant"));string path=Path.Combine(Scratch,name+".sh");
        File.WriteAllText(path,"#!/bin/sh\nprintf '%s' \"$$\" > '"+PidPath(name,"parent")+"'\nsleep 600 >/dev/null &\nprintf '%s' \"$!\" > '"+PidPath(name,"descendant")+"'\nexit 0\n");
        File.SetUnixFileMode(path,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);return path;
    }
    /// <summary>Names only fixture-owned parent or descendant receipts without inspecting unrelated processes.</summary>
    static string PidPath(string name,string role)=>Path.Combine(Scratch,name+"-"+role+".pid");
    /// <summary>Waits for an explicit owned PID receipt using a bounded helper-start deadline.</summary>
    static async Task<int> ReadPidAsync(string name,string role) {
        string path=PidPath(name,role);for(int attempt=0;attempt<300;attempt++) {if(File.Exists(path) && int.TryParse(await File.ReadAllTextAsync(path),out int pid)) {return pid;}await Task.Delay(10);}throw new TimeoutException("Inherited-stderr helper did not start.");
    }
    /// <summary>Verifies the direct parent has exited before exercising the inherited-pipe failure condition.</summary>
    static async Task WaitForExitAsync(int pid) {try {using var parent=Process.GetProcessById(pid);await parent.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3));}catch(ArgumentException) { }}
    /// <summary>Requires the fixture-owned descendant to retain the stderr pipe during the assertion.</summary>
    static void AssertRunning(int pid) {using var descendant=Process.GetProcessById(pid);Assert.False(descendant.HasExited);}
    /// <summary>Stops only the explicitly recorded test descendant after every assertion, including RED failures.</summary>
    static void KillDescendant(string name) {
        string path=PidPath(name,"descendant");if(!File.Exists(path)) {return;}
        try {using var descendant=Process.GetProcessById(int.Parse(File.ReadAllText(path)));if(!descendant.HasExited) {descendant.Kill();descendant.WaitForExit(3000);}}catch(ArgumentException) { }
    }
}
