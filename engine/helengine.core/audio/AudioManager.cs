namespace helengine {
    /// <summary>
    /// Coordinates shared runtime audio playback and bus state over one platform backend.
    /// </summary>
    public sealed class AudioManager {
        readonly IAudioBackend Backend;
        readonly Dictionary<string, AudioBus> BusesById;
        readonly HashSet<int> ActiveVoiceIds;
        /// <summary>Optional capability resolved once at construction.</summary>
        readonly ISpatialAudioBackend SpatialBackend;
        /// <summary>Reusable completed-voice storage avoids allocating on each maintenance tick.</summary>
        readonly List<int> CompletedVoiceIds = new List<int>();
        /// <summary>Registered event defaults, independent of game asset naming conventions.</summary>
        readonly Dictionary<string, AudioEventDefinition> EventsById = new Dictionary<string, AudioEventDefinition>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Initializes one audio manager over the supplied backend.
        /// </summary>
        /// <param name="backend">Platform-owned backend implementation.</param>
        public AudioManager(IAudioBackend backend) {
            Backend = backend ?? throw new ArgumentNullException(nameof(backend));
            BusesById = new Dictionary<string, AudioBus>(StringComparer.OrdinalIgnoreCase) {
                ["master"] = new AudioBus("master"),
                ["music"] = new AudioBus("music"),
                ["sfx"] = new AudioBus("sfx")
            };
            ActiveVoiceIds = new HashSet<int>();
            SupportsStartOffset = backend is ISeekableAudioBackend;
            SpatialBackend = backend is ISpatialAudioBackend spatial ? spatial : null;
        }

        /// <summary>
        /// Gets whether the backend starts playback at <see cref="AudioPlaybackRequest.StartOffsetSeconds"/>. Decided once
        /// from the backend type, so per-frame callers read a plain flag.
        /// </summary>
        public bool SupportsStartOffset { get; }

        /// <summary>Whether the backend supports live mono emitter and listener updates.</summary>
        public bool SupportsSpatialAudio => SpatialBackend != null && SpatialBackend.SupportsSpatial;

        /// <summary>Registers or replaces an event with a snapshot of its playback defaults.</summary>
        public void RegisterEvent(string eventId, AudioEventDefinition definition) {
            if (string.IsNullOrWhiteSpace(eventId)) { throw new ArgumentException("Event id is required.", nameof(eventId)); }
            if (definition == null) { throw new ArgumentNullException(nameof(definition)); }
            ValidateRequest(definition.Request);
            EventsById[eventId] = new AudioEventDefinition(definition.Asset, CopyRequest(definition.Request));
        }

        /// <summary>Starts a named event, optionally replacing emitter placement while retaining event playback defaults.</summary>
        public int PlayEvent(string eventId, audio.blocks.AudioVoiceParameters voiceParameters = null) {
            if (string.IsNullOrWhiteSpace(eventId)) { throw new ArgumentException("Event id is required.", nameof(eventId)); }
            if (!EventsById.TryGetValue(eventId, out AudioEventDefinition definition)) { throw new KeyNotFoundException("Audio event was not registered: " + eventId); }
            AudioPlaybackRequest request = CopyRequest(definition.Request);
            if (voiceParameters != null) { request.VoiceParameters = voiceParameters; }
            return Play(definition.Asset, request);
        }

        /// <summary>Changes listener orientation and position through an explicitly supported backend.</summary>
        public void SetListener(audio.blocks.AudioListenerPose listener) {
            if (listener == null) { throw new ArgumentNullException(nameof(listener)); }
            if (!SupportsSpatialAudio) { throw new NotSupportedException("Backend does not support spatial audio."); }
            SpatialBackend.SetListener(listener);
        }

        /// <summary>Changes a tracked emitter without restarting its voice.</summary>
        public void SetVoiceParameters(int voiceId, audio.blocks.AudioVoiceParameters parameters) {
            if (parameters == null) { throw new ArgumentNullException(nameof(parameters)); }
            parameters.Validate();
            if (!SupportsSpatialAudio) { throw new NotSupportedException("Backend does not support spatial audio."); }
            if (!ActiveVoiceIds.Contains(voiceId)) { throw new ArgumentException("Voice is not active.", nameof(voiceId)); }
            SpatialBackend.SetVoiceParameters(voiceId, parameters);
        }

        /// <summary>Updates a live emitter without restarting it; false identifies an expired or untracked voice, including completion during output rendering.</summary>
        public bool TrySetVoiceParameters(int voiceId, audio.blocks.AudioVoiceParameters parameters) {
            if (parameters == null) { throw new ArgumentNullException(nameof(parameters)); }
            parameters.Validate();
            if (!SupportsSpatialAudio) { throw new NotSupportedException("Backend does not support spatial audio."); }
            if (!ActiveVoiceIds.Contains(voiceId)) { return false; }
            if (SpatialBackend.TrySetVoiceParameters(voiceId, parameters)) { return true; }
            ActiveVoiceIds.Remove(voiceId);
            return false;
        }

        /// <summary>
        /// Starts playback of one resolved audio asset using the supplied request.
        /// </summary>
        /// <param name="asset">Resolved audio asset to play.</param>
        /// <param name="request">Playback request parameters.</param>
        /// <returns>Backend-owned voice identifier.</returns>
        public int Play(AudioAsset asset, AudioPlaybackRequest request) {
            if (asset == null) {
                throw new ArgumentNullException(nameof(asset));
            }

            AudioPlaybackRequest effectiveRequest = request ?? new AudioPlaybackRequest();
            ValidateRequest(effectiveRequest);
            if (effectiveRequest.VoiceParameters != null && !SupportsSpatialAudio) { throw new NotSupportedException("Backend does not support emitter parameters."); }
            string busId = string.IsNullOrWhiteSpace(effectiveRequest.BusId) ? "master" : effectiveRequest.BusId;
            GetOrCreateBus(busId);
            int voiceId = Backend.Play(asset, effectiveRequest);
            ActiveVoiceIds.Add(voiceId);
            return voiceId;
        }

        /// <summary>
        /// Stops one active voice when it is currently tracked.
        /// </summary>
        /// <param name="voiceId">Backend-owned voice identifier.</param>
        public void Stop(int voiceId) {
            if (!ActiveVoiceIds.Remove(voiceId)) {
                return;
            }

            Backend.Stop(voiceId);
        }

        /// <summary>
        /// Applies one gain update to the supplied bus.
        /// </summary>
        /// <param name="busId">Stable bus identifier.</param>
        /// <param name="gain">Linear gain multiplier.</param>
        public void SetBusGain(string busId, float gain) {
            audio.blocks.AudioSpatializer.ValidateGain(gain);
            AudioBus bus = GetOrCreateBus(busId);
            bus.Gain = gain;
            Backend.SetBusGain(bus.BusId, gain);
        }

        /// <summary>
        /// Applies one pause-state update to the supplied bus.
        /// </summary>
        /// <param name="busId">Stable bus identifier.</param>
        /// <param name="paused">True to pause; false to resume.</param>
        public void SetBusPaused(string busId, bool paused) {
            AudioBus bus = GetOrCreateBus(busId);
            bus.Paused = paused;
            Backend.SetBusPaused(bus.BusId, paused);
        }

        /// <summary>
        /// Advances backend maintenance and drops any voices that have already finished.
        /// </summary>
        public void Update() {
            Backend.Update();

            if (ActiveVoiceIds.Count == 0) {
                return;
            }

            CompletedVoiceIds.Clear();
            foreach (int voiceId in ActiveVoiceIds) {
                if (!Backend.IsPlaying(voiceId)) {
                    CompletedVoiceIds.Add(voiceId);
                }
            }

            for (int index = 0; index < CompletedVoiceIds.Count; index++) {
                ActiveVoiceIds.Remove(CompletedVoiceIds[index]);
            }
        }

        /// <summary>Rejects nonfinite playback state before it reaches a platform backend.</summary>
        static void ValidateRequest(AudioPlaybackRequest request) {
            audio.blocks.AudioSpatializer.ValidateVoiceGain(request.Gain);
            if (!float.IsFinite(request.StartOffsetSeconds)) { throw new ArgumentOutOfRangeException(nameof(request.StartOffsetSeconds)); }
            if (request.VoiceParameters != null) { request.VoiceParameters.Validate(); }
        }

        /// <summary>Copies event defaults so one play cannot mutate later event instances.</summary>
        static AudioPlaybackRequest CopyRequest(AudioPlaybackRequest request) {
            return new AudioPlaybackRequest(request.VoiceParameters) {
                BusId = request.BusId,
                Gain = request.Gain,
                Loop = request.Loop,
                StartOffsetSeconds = request.StartOffsetSeconds
            };
        }

        /// <summary>
        /// Returns one tracked bus, creating it on first use.
        /// </summary>
        /// <param name="busId">Stable bus identifier.</param>
        /// <returns>A manager-owned audio bus that callers may borrow for immediate state updates.</returns>
        [NativeBorrowedReturn]
        AudioBus GetOrCreateBus(string busId) {
            if (string.IsNullOrWhiteSpace(busId)) {
                busId = "master";
            }

            if (BusesById.TryGetValue(busId, out AudioBus bus)) {
                return bus;
            }

            bus = new AudioBus(busId);
            BusesById.Add(busId, bus);
            return bus;
        }
    }
}
