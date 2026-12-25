using System.Buffers.Binary;
using helengine.audio.blocks;

namespace helengine {
    /// <summary>Adds opt-in shared mixer playback while retaining the legacy WaveOut path for ordinary requests.</summary>
    public sealed partial class WindowsAudioBackend {
        /// <summary>Optional caller-owned shared mixer; absence preserves legacy capability reporting.</summary>
        readonly AudioBlockMixer BlockMixer;
        /// <summary>Maps common backend identifiers to mixer identifiers without colliding with WaveOut voices.</summary>
        readonly Dictionary<int, int> BlockVoiceIds = new Dictionary<int, int>();
        /// <summary>Reuses completed identifier storage during frame maintenance.</summary>
        readonly List<int> CompletedBlockIds = new List<int>();
        /// <summary>Optional physical output, kept separate so offline rendering needs no device.</summary>
        WindowsBlockAudioOutput BlockOutput;
        /// <summary>Enables spatial requests against the supplied mixer without opening an output device.</summary>
        public WindowsAudioBackend(AudioBlockMixer mixer) : this() {
            BlockMixer = mixer ?? throw new ArgumentNullException(nameof(mixer));
        }
        /// <summary>Reports spatial control only when a shared mixer was explicitly configured.</summary>
        public bool SupportsSpatial => BlockMixer != null;
        /// <summary>Starts the configured mixer on the default output after exact layout preflight.</summary>
        public void StartBlockOutput(bool allowSampleRateConversion = false) {
            RequireMixer();
            if (BlockOutput != null) { throw new InvalidOperationException("Block output is already active."); }
            WindowsBlockAudioOutput output = new WindowsBlockAudioOutput();
            output.Start(BlockMixer, allowSampleRateConversion);
            BlockOutput = output;
        }
        /// <summary>Stops physical output while leaving offline mixer voices and their cursors intact.</summary>
        public void StopBlockOutput() {
            BlockOutput?.Dispose();
            BlockOutput = null;
        }
        /// <summary>Updates the shared mixer listener without affecting any legacy WaveOut voice.</summary>
        public void SetListener(AudioListenerPose listener) {
            RequireMixer();
            BlockMixer.SetListener(listener);
        }
        /// <summary>Updates one opt-in voice, explicitly rejecting legacy identifiers.</summary>
        public void SetVoiceParameters(int voiceId, AudioVoiceParameters parameters) {
            RequireMixer();
            if (!BlockVoiceIds.TryGetValue(voiceId, out int blockId)) { throw new ArgumentException("Voice was not created by the block mixer.", nameof(voiceId)); }
            BlockMixer.SetVoiceParameters(blockId, parameters);
        }
        /// <summary>Atomically updates a mapped mixer voice or returns false after completion; invalid parameters and legacy voice routing remain errors.</summary>
        public bool TrySetVoiceParameters(int voiceId, AudioVoiceParameters parameters) {
            if (parameters == null) { throw new ArgumentNullException(nameof(parameters)); }
            parameters.Validate();
            RequireMixer();
            if (BlockVoiceIds.TryGetValue(voiceId, out int blockId)) { return BlockMixer.TrySetVoiceParameters(blockId, parameters); }
            if (VoicesById.ContainsKey(voiceId)) { throw new ArgumentException("Voice was not created by the block mixer.", nameof(voiceId)); }
            return false;
        }
        /// <summary>Converts declared mono PCM16 only; decoding, channel reduction and resampling are never implicit.</summary>
        int PlayBlockVoice(AudioAsset asset, AudioPlaybackRequest request) {
            RequireMixer();
            if (asset.Channels != 1 || asset.SampleRate != BlockMixer.SampleRate || asset.EncodedBytes == null
                || asset.EncodedBytes.Length == 0 || asset.EncodedBytes.Length % 2 != 0) {
                throw new NotSupportedException("Block playback requires nonempty little endian mono PCM16 at the mixer's exact sample rate.");
            }
            if (!string.Equals(asset.EncodingFamilyId, "pcm16", StringComparison.OrdinalIgnoreCase)) {
                throw new NotSupportedException($"Block playback does not decode encoding '{asset.EncodingFamilyId}'; declare pcm16 after decoding.");
            }
            if (!float.IsFinite(request.StartOffsetSeconds) || request.StartOffsetSeconds < 0f) { throw new ArgumentOutOfRangeException(nameof(request.StartOffsetSeconds)); }
            short[] samples = new short[asset.EncodedBytes.Length / 2];
            for (int i = 0; i < samples.Length; i++) { samples[i] = BinaryPrimitives.ReadInt16LittleEndian(asset.EncodedBytes.AsSpan(i * 2, 2)); }
            AudioVoiceParameters parameters = new AudioVoiceParameters();
            parameters.CopyFrom(request.VoiceParameters);
            parameters.BusId = NormalizeBusId(request.BusId);
            parameters.Gain = request.Gain;
            parameters.Loop = request.Loop;
            parameters.StartFrame = (int)Math.Min(samples.Length, Math.Floor(request.StartOffsetSeconds * (double)asset.SampleRate));
            int mixerId = BlockMixer.Play(samples, parameters);
            int id = nextVoiceId++;
            BlockVoiceIds.Add(id, mixerId);
            return id;
        }
        /// <summary>Stops a mapped mixer voice and returns whether this backend identifier belonged to it.</summary>
        bool StopBlockVoice(int voiceId) {
            if (!BlockVoiceIds.Remove(voiceId, out int mixerId)) { return false; }
            BlockMixer.Stop(mixerId);
            return true;
        }
        /// <summary>Retires completed mappings without opening or querying Windows audio devices.</summary>
        void UpdateBlockVoices() {
            CompletedBlockIds.Clear();
            foreach (KeyValuePair<int, int> voice in BlockVoiceIds) { if (!BlockMixer.IsPlaying(voice.Value)) { CompletedBlockIds.Add(voice.Key); } }
            foreach (int id in CompletedBlockIds) { BlockVoiceIds.Remove(id); }
        }
        /// <summary>Rejects optional operations when the caller selected the legacy constructor.</summary>
        void RequireMixer() {
            if (BlockMixer == null) { throw new NotSupportedException("Configure WindowsAudioBackend with an AudioBlockMixer to enable spatial block playback."); }
        }
    }
}
