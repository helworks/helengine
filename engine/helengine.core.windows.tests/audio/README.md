# Windows block audio regressions

These xUnit tests run entirely in memory. They neither enumerate Windows endpoints nor initialize a playback stream. They belong to the existing `helengine.core.windows.tests` project; no additional package or test framework is required.

Coverage includes explicit stereo/5.1/7.1 masks and IEEE float subtype, interleaved speaker order, PCM16 signed little endian decoding, legacy PCM bytes, whole-frame boundaries and output offsets, looping and start-offset/end seeks, paused cursor preservation, voice parameter changes, bus/master multiplication, invalid format rejection, bounded queue wrap/atomic overrun/seek flush and counted underrun silence. The WDL duration test converts one output second from44100 to48000Hz for2/6/8 channels, allowing bounded filter lookahead and checking each channel independently.

With a leased Sweet Storage folder assigned to `$work`, run the audio-only subset from the engine checkout:

```powershell
$env:TEMP = $env:TMP = $env:DOTNET_CLI_HOME = $work
$env:DOTNET_PROCESSOR_COUNT = '2'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
& C:\dev\helprojs\Invoke-QuietTask.ps1 {
    dotnet test 'C:\dev\helworks\helengine\engine\helengine.core.windows.tests\helengine.core.windows.tests.csproj' -c Release -m:1 --disable-build-servers --artifacts-path "$work\sdk" --filter 'FullyQualifiedName~helengine.core.windows.tests.audio' --results-directory "$work\results"
}
```

## Optional read-only endpoint inspection

Keep real device queries outside the regression suite. An application or separate probe can call the following before opening its session:

```csharp
WindowsAudioBlockQueue queue = new WindowsAudioBlockQueue(44100, 2, 3, 44100);
WindowsAudioOutputProbe probe = WindowsBlockAudioOutput.ProbeDefaultOutput(queue, allowSampleRateConversion: true);
Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(probe));
```

Use channelCount6/mask0x3F for5.1 FL FR FC LFE BL BR and channelCount8/mask0x63F for7.1 FL FR FC LFE BL BR SL SR. Unknown or differently configured layouts must not silently substitute another speaker order. This call reads the default multimedia render endpoint, its mix layout and format acceptance. It does not call Init, Play or Render, emit audio or change settings. `CanStart` is negotiation evidence only; it does not prove physical speaker output.

Explicitly enabled WDL conversion changes only output frequency. `SourceSampleRate` and queue counters remain in the original producer clock; `OutputSampleRate` reports the negotiated frequency. A stereo endpoint cannot satisfy5.1 or7.1 even when it accepts the output frequency.
