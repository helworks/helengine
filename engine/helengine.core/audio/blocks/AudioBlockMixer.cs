namespace helengine.audio.blocks {
    /// <summary>Bounded block mixer for borrowed mono PCM16. Control and rendering serialize on one lock; steady rendering allocates no buffers.</summary>
    public sealed class AudioBlockMixer : IAudioBlockSource {
        /// <summary>Synchronization shared by output callback and control operations.</summary>
        readonly object Sync = new object();
        /// <summary>Fixed capacity voice slots.</summary>
        readonly AudioBlockVoice[] Voices;
        /// <summary>Persistent bus state; creating a new group allocates only on the control path.</summary>
        readonly Dictionary<string, AudioBlockBus> Buses = new Dictionary<string, AudioBlockBus>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Current immutable listener pose.</summary>
        AudioListenerPose Listener = new AudioListenerPose(new AudioPoint3(0, 0, 0), new AudioPoint3(0, 0, 1), new AudioPoint3(0, 1, 0));
        /// <summary>Monotonic identifiers avoid stale controls mutating a reused slot.</summary>
        int NextId;
        /// <summary>Fixed float PCM contract uses wide accumulation so even 4096 voices at float.MaxValue remain finite until final clipping.</summary>
        readonly double[] Accumulator = new double[8];
        /// <summary>Initializes all fixed mixing storage and rejects invalid sample rates or capacities.</summary>
        public AudioBlockMixer(int sampleRate, AudioOutputLayout layout, int maxVoices = 64) {
            if (sampleRate < 1 || sampleRate > 384000) { throw new ArgumentOutOfRangeException(nameof(sampleRate)); }
            if (maxVoices < 1 || maxVoices > 4096) { throw new ArgumentOutOfRangeException(nameof(maxVoices)); }
            SampleRate = sampleRate; Layout = layout;
            ChannelCount = AudioSpatializer.GetChannelCount(layout); ChannelMask = AudioSpatializer.GetChannelMask(layout);
            Voices = new AudioBlockVoice[maxVoices];
            for (int i = 0; i < Voices.Length; i++) { Voices[i] = new AudioBlockVoice(); }
            Buses.Add("master", new AudioBlockBus());
        }
        /// <summary>Frames per second of both borrowed PCM and output.</summary>
        public int SampleRate { get; }
        /// <summary>Configured output speaker profile.</summary>
        public AudioOutputLayout Layout { get; }
        /// <summary>Output speakers per frame, independent of mono source channels.</summary>
        public int ChannelCount { get; }
        /// <summary>Explicit Windows-compatible speaker mask.</summary>
        public int ChannelMask { get; }
        /// <summary>Starts borrowed mono PCM16 at the mixer's sample rate; no decoding or resampling occurs.</summary>
        public int Play(short[] monoPcm, AudioVoiceParameters parameters) {
            if (monoPcm == null || monoPcm.Length == 0) { throw new ArgumentException("Nonempty mono PCM16 is required.", nameof(monoPcm)); }
            if (parameters == null) { throw new ArgumentNullException(nameof(parameters)); }
            parameters.Validate();
            lock (Sync) {
                for (int i = 0; i < Voices.Length; i++) {
                    AudioBlockVoice voice = Voices[i];
                    if (voice.Id != 0) { continue; }
                    if (NextId == int.MaxValue) { throw new InvalidOperationException("Voice identifier range exhausted."); }
                    GetBus(parameters.BusId);
                    voice.Parameters.CopyFrom(parameters); voice.Samples = monoPcm;
                    voice.Cursor = Math.Min(parameters.StartFrame, monoPcm.Length); voice.Id = ++NextId;
                    return voice.Id;
                }
                throw new InvalidOperationException("Audio voice capacity exhausted.");
            }
        }
        /// <summary>Replaces parameters without restarting the source cursor, including while its bus is paused.</summary>
        public void SetVoiceParameters(int voiceId, AudioVoiceParameters parameters) {
            if (parameters == null) { throw new ArgumentNullException(nameof(parameters)); }
            parameters.Validate();
            lock (Sync) { AudioBlockVoice voice = FindVoice(voiceId); GetBus(parameters.BusId); voice.Parameters.CopyFrom(parameters); }
        }
        /// <summary>Atomically updates an active voice or returns false after completion; malformed parameters are always rejected.</summary>
        public bool TrySetVoiceParameters(int voiceId, AudioVoiceParameters parameters) {
            if (parameters == null) { throw new ArgumentNullException(nameof(parameters)); }
            parameters.Validate();
            lock (Sync) {
                for (int i = 0; i < Voices.Length; i++) {
                    AudioBlockVoice voice = Voices[i];
                    if (voiceId != 0 && voice.Id == voiceId) {
                        GetBus(parameters.BusId); voice.Parameters.CopyFrom(parameters); return true;
                    }
                }
                return false;
            }
        }
        /// <summary>Moves an active voice to an absolute mono frame; end-of-source loops wrap at the next render.</summary>
        public void SeekVoice(int voiceId, int frame) {
            if (frame < 0) { throw new ArgumentOutOfRangeException(nameof(frame)); }
            lock (Sync) { AudioBlockVoice voice = FindVoice(voiceId); voice.Cursor = Math.Min(frame, voice.Samples.Length); }
        }
        /// <summary>Updates the immutable listener pose without restarting voices.</summary>
        public void SetListener(AudioListenerPose listener) {
            if (listener == null) { throw new ArgumentNullException(nameof(listener)); }
            lock (Sync) { Listener = listener; }
        }
        /// <summary>Updates a group volume; master multiplies all voices exactly once.</summary>
        public void SetBusGain(string busId, float gain) { AudioSpatializer.ValidateGain(gain); lock (Sync) { GetBus(busId).Gain = gain; } }
        /// <summary>Freezes or resumes the group's source cursors; master pauses every group.</summary>
        public void SetBusPaused(string busId, bool paused) { lock (Sync) { GetBus(busId).Paused = paused; } }
        /// <summary>Stops an active identifier; repeated stop is harmless.</summary>
        public void Stop(int voiceId) {
            lock (Sync) { for (int i = 0; i < Voices.Length; i++) { if (Voices[i].Id == voiceId && voiceId != 0) { Release(Voices[i]); return; } } }
        }
        /// <summary>Reports paused voices as active and retired identifiers as inactive.</summary>
        public bool IsPlaying(int voiceId) {
            lock (Sync) { for (int i = 0; i < Voices.Length; i++) { if (voiceId != 0 && Voices[i].Id == voiceId) { return true; } } return false; }
        }
        /// <summary>Overwrites a scalar-offset range with interleaved frames, sums every voice, then hard clips once to [-1,1].</summary>
        public void Render(float[] interleaved, int offset, int frameCount) {
            if (interleaved == null) { throw new ArgumentNullException(nameof(interleaved)); }
            if (frameCount < 0 || offset < 0 || offset > interleaved.Length || frameCount > (interleaved.Length - offset) / ChannelCount) { throw new ArgumentOutOfRangeException(nameof(frameCount)); }
            int samples = frameCount * ChannelCount;
            lock (Sync) {
                Array.Clear(interleaved, offset, samples);
                AudioBlockBus master = Buses["master"];
                if (master.Paused || frameCount == 0) { return; }
                for (int slot = 0; slot < Voices.Length; slot++) {
                    AudioBlockVoice voice = Voices[slot];
                    if (voice.Id == 0) { continue; }
                    AudioBlockBus bus = Buses[voice.Parameters.BusId];
                    voice.BusGain = bus.Paused ? -1f : master.Gain * (ReferenceEquals(bus, master) ? 1f : bus.Gain);
                    AudioSpatializer.CalculateGains(Layout, Listener, voice.Parameters, voice.Gains, 0);
                }
                for (int frame = 0; frame < frameCount; frame++) {
                    Array.Clear(Accumulator, 0, ChannelCount);
                    for (int slot = 0; slot < Voices.Length; slot++) {
                        AudioBlockVoice voice = Voices[slot];
                        if (voice.Id == 0 || voice.BusGain < 0f) { continue; }
                        if (voice.Cursor == voice.Samples.Length) {
                            if (!voice.Parameters.Loop) { Release(voice); continue; }
                            voice.Cursor = 0;
                        }
                        double sample = voice.Samples[voice.Cursor++] * (1.0 / 32768.0) * voice.BusGain;
                        for (int channel = 0; channel < ChannelCount; channel++) { Accumulator[channel] += sample * voice.Gains[channel]; }
                        if (voice.Cursor == voice.Samples.Length && !voice.Parameters.Loop) { Release(voice); }
                    }
                    int target = offset + frame * ChannelCount;
                    for (int channel = 0; channel < ChannelCount; channel++) { interleaved[target + channel] = (float)Math.Clamp(Accumulator[channel], -1.0, 1.0); }
                }
            }
        }
        /// <summary>Finds or creates a group on the control path.</summary>
        [NativeBorrowedReturn]
        AudioBlockBus GetBus(string busId) {
            if (string.IsNullOrWhiteSpace(busId)) { throw new ArgumentException("A bus identifier is required.", nameof(busId)); }
            if (!Buses.TryGetValue(busId, out AudioBlockBus bus)) { bus = new AudioBlockBus(); Buses.Add(busId, bus); }
            return bus;
        }
        /// <summary>Resolves an active identifier and rejects stale control updates explicitly.</summary>
        AudioBlockVoice FindVoice(int voiceId) {
            for (int i = 0; i < Voices.Length; i++) { if (voiceId != 0 && Voices[i].Id == voiceId) { return Voices[i]; } }
            throw new ArgumentException("Voice is no longer active.", nameof(voiceId));
        }
        /// <summary>Releases a borrowed source without allocating a retirement record.</summary>
        static void Release(AudioBlockVoice voice) { voice.Id = 0; voice.Samples = null; voice.Cursor = 0; }
    }
}
