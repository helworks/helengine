using NAudio.CoreAudioApi;
using NAudio.Wave;
using helengine.audio.blocks;

namespace helengine {
    /// <summary>Owns one optional WASAPI block output; construction and probing never emit audio.</summary>
    public sealed class WindowsBlockAudioOutput : IAudioBlockOutput {
        /// <summary>Buffer duration requested from WASAPI, in milliseconds. Hardware latency can differ.</summary>
        public const int RequestedLatencyMilliseconds = 40;
        /// <summary>Active WASAPI output, created only after exact endpoint negotiation.</summary>
        WasapiOut Output;
        /// <summary>Endpoint retained for the full playback lifetime.</summary>
        MMDevice Device;
        /// <summary>Publishes a device-thread failure to the game or launcher thread.</summary>
        Exception LastPlaybackError;
        /// <summary>Retains completed source and output acquisition counters for the current or last session.</summary>
        WindowsAudioMeteredProvider MeteredProvider;
        /// <summary>Last adjusted device clock sampled before an abrupt or drained stop resets NAudio's clock.</summary>
        long LastDevicePositionFrames;
        /// <summary>Identifies the Windows adapter in portable playback diagnostics.</summary>
        public string Name => "wasapi";
        /// <summary>Diagnostic supplied by a playback thread failure.</summary>
        public Exception PlaybackError => Volatile.Read(ref LastPlaybackError);
        /// <summary>Negotiates the default endpoint through the shared contract without opening a stream.</summary>
        IAudioBlockOutputProbe IAudioBlockOutput.Probe(IAudioBlockSource source, bool allowSampleRateConversion) {
            return ProbeDefaultOutput(source, allowSampleRateConversion);
        }
        /// <summary>Returns the same snapshot as the typed Windows API, including any retained stop counters.</summary>
        IAudioBlockOutputProgress IAudioBlockOutput.GetProgress() {
            return GetProgress();
        }
        /// <summary>Preserves the one-millisecond WASAPI polling interval while the endpoint consumes the audio tail.</summary>
        void IAudioBlockOutput.WaitForNextPoll() {
            if (Output == null) { throw new InvalidOperationException("Cannot poll an inactive Windows audio output."); }
            Thread.Sleep(1);
        }
        /// <summary>Reads the default multimedia render endpoint without initializing a stream or changing device settings.</summary>
        public static WindowsAudioOutputProbe ProbeDefaultOutput(IAudioBlockSource source, bool allowSampleRateConversion = false) {
            WindowsAudioBlockFormat.Create(source);
            using MMDeviceEnumerator enumerator = new MMDeviceEnumerator();
            using MMDevice device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return Probe(device, source, allowSampleRateConversion);
        }
        /// <summary>Starts only after verifying the same endpoint that will be opened; unsupported layouts fail before Play.</summary>
        public void Start(IAudioBlockSource source, bool allowSampleRateConversion = false, bool collectProgress = false) {
            if (Output != null) {
                throw new InvalidOperationException("Block output is already initialized; stop it before replacing its source.");
            }
            WindowsAudioBlockProvider provider = new WindowsAudioBlockProvider(source);
            using MMDeviceEnumerator enumerator = new MMDeviceEnumerator();
            MMDevice device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            WasapiOut output = null;
            try {
                WindowsAudioOutputProbe probe = Probe(device, source, allowSampleRateConversion);
                if (!probe.CanStart) {
                    throw new NotSupportedException($"Endpoint {probe.EndpointName}: requested {source.ChannelCount}ch mask 0x{source.ChannelMask:X}, source {source.SampleRate}Hz, output {probe.OutputSampleRate}Hz; endpoint {probe.MixChannels}ch mask 0x{probe.MixChannelMask:X}; WASAPI accepted={probe.FormatAccepted}, layout matches={probe.LayoutMatches}.");
                }
                output = WindowsAudioCallbackContext.CreateWithoutContext(() => new WasapiOut(device, AudioClientShareMode.Shared, true, RequestedLatencyMilliseconds));
                output.PlaybackStopped += OnPlaybackStopped;
                IWaveProvider actualProvider;
                if (probe.SampleRateConversion) {
                    WindowsAudioResampledProvider converted = new WindowsAudioResampledProvider(source, probe.OutputSampleRate);
                    MeteredProvider = collectProgress ? new WindowsAudioMeteredProvider(converted, source.SampleRate, () => converted.SourceFramesRequested) : null;
                    actualProvider = converted;
                } else {
                    MeteredProvider = collectProgress ? new WindowsAudioMeteredProvider(provider, source.SampleRate, () => provider.SourceFramesRequested) : null;
                    actualProvider = provider;
                }
                output.Init(MeteredProvider ?? actualProvider);
                LastPlaybackError = null;
                LastDevicePositionFrames = 0;
                Device = device;
                Output = output;
                output.Play();
            } catch (Exception error) {
                RecordError(error);
                try { output?.Dispose(); } catch (Exception disposalError) { RecordError(disposalError); }
                try { device.Dispose(); } catch (Exception disposalError) { RecordError(disposalError); }
                Output = null;
                Device = null;
                throw;
            }
        }
        /// <summary>Captures completed acquisitions and a separately labelled adjusted device clock; callers serialize this with Start/Dispose.</summary>
        public WindowsAudioOutputProgress GetProgress() {
            if (MeteredProvider == null) { return null; }
            bool active = Output != null;
            if (active) {
                try {
                    LastDevicePositionFrames = WindowsAudioOutputProgress.BytesToFrames(Output.GetPosition(), Output.OutputWaveFormat.BlockAlign);
                } catch (Exception error) {
                    RecordError(error);
                    throw;
                }
            }
            return MeteredProvider?.Capture(LastDevicePositionFrames, active, active);
        }
        /// <summary>Stops and releases only this output; the caller owns the source.</summary>
        public void Dispose() {
            Stop();
        }
        /// <summary>Joins pending reads before disposing the stream, retaining final progress for the owner.</summary>
        public void Stop() {
            if (Output != null) {
                Exception teardownError = null;
                try { GetProgress(); } catch (Exception error) { teardownError = error; }
                try { Output.Stop(); } catch (Exception error) { RecordError(error); teardownError = error; }
                try { Output.Dispose(); } catch (Exception error) { RecordError(error); teardownError = error; }
                try { Device.Dispose(); } catch (Exception error) { RecordError(error); teardownError = error; }
                finally {
                    Output = null;
                    Device = null;
                }
                if (teardownError != null) { throw new InvalidOperationException("Windows audio output teardown failed.", PlaybackError); }
            }
        }
        /// <summary>Retains callback failures for the launcher or runtime caller instead of showing a dialog.</summary>
        void OnPlaybackStopped(object sender, StoppedEventArgs args) {
            if (ReferenceEquals(sender, Output) && args.Exception != null) { RecordError(args.Exception); }
        }
        /// <summary>Retains all distinct failures without letting a normal stop erase a previous device or provider error.</summary>
        void RecordError(Exception error) {
            Exception previous;
            Exception replacement;
            do {
                previous = Volatile.Read(ref LastPlaybackError);
                if (ReferenceEquals(previous, error)) { return; }
                replacement = previous == null ? error : new AggregateException("Multiple Windows audio output failures.", previous, error);
            } while (!ReferenceEquals(Interlocked.CompareExchange(ref LastPlaybackError, replacement, previous), previous));
        }
        /// <summary>Negotiates explicitly without invoking Init, Play or any device configuration API.</summary>
        static WindowsAudioOutputProbe Probe(MMDevice device, IAudioBlockSource source, bool allowSampleRateConversion) {
            using AudioClient client = device.AudioClient;
            WaveFormat mix = client.MixFormat;
            int outputRate = allowSampleRateConversion ? mix.SampleRate : source.SampleRate;
            WaveFormat format = WindowsAudioBlockFormat.Create(source, outputRate);
            return new WindowsAudioOutputProbe {
                SourceSampleRate = source.SampleRate, OutputSampleRate = outputRate,
                EndpointId = device.ID, EndpointName = device.FriendlyName,
                MixSampleRate = mix.SampleRate, MixChannels = mix.Channels,
                MixChannelMask = WindowsAudioBlockFormat.GetChannelMask(mix),
                LayoutMatches = WindowsAudioBlockFormat.IsExactLayout(format, mix),
                FormatAccepted = client.IsFormatSupported(AudioClientShareMode.Shared, format)
            };
        }
    }
}
