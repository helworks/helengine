namespace helengine {
    /// <summary>
    /// Plays one authored audio clip through the shared runtime audio manager.
    /// </summary>
    public sealed class AudioSourceComponent : UpdateComponent {
        AudioAsset ClipValue;
        bool PlayOnStartValue = true;
        bool LoopValue;
        string BusIdValue = "master";
        float GainValue = 1f;
        int ActiveVoiceIdValue = -1;
        /// <summary>Optional block playback configuration; null preserves the legacy backend and stereo assets.</summary>
        audio.blocks.AudioVoiceParameters VoiceParametersValue;
        /// <summary>Reusable snapshot isolates live playback from mutable authored values without per-update allocations.</summary>
        audio.blocks.AudioVoiceParameters EffectiveVoiceParameters;
        /// <summary>Remembers whether the current voice was started through block playback.</summary>
        bool ActiveUsesBlockPlayback;
        /// <summary>Retains the playing clip's loop default even if the authored Clip reference changes before the next Play.</summary>
        bool ActiveClipDefaultLoop;

        /// <summary>Opts into mono block playback when nonnull; Spatial selects world-positioned 3D, false selects panned 2D. Stop before switching between null and nonnull during playback. Source bus, gain and loop override corresponding parameter values.</summary>
        public audio.blocks.AudioVoiceParameters VoiceParameters {
            get { return VoiceParametersValue; }
            set {
                if (ActiveVoiceIdValue >= 0 && (value == null) != (VoiceParametersValue == null)) { throw new InvalidOperationException("Stop playback before changing between legacy and block routing."); }
                VoiceParametersValue = value;
            }
        }

        /// <summary>
        /// Gets or sets the authored clip referenced by this source.
        /// </summary>
        public AudioAsset Clip {
            get { return ClipValue; }
            set { ClipValue = value; }
        }

        /// <summary>
        /// Gets or sets whether playback should begin automatically once the component joins an initialized hierarchy.
        /// </summary>
        public bool PlayOnStart {
            get { return PlayOnStartValue; }
            set { PlayOnStartValue = value; }
        }

        /// <summary>
        /// Gets or sets whether playback should loop regardless of the clip default.
        /// </summary>
        public bool Loop {
            get { return LoopValue; }
            set { LoopValue = value; }
        }

        /// <summary>
        /// Gets or sets the target mixer bus identifier.
        /// </summary>
        public string BusId {
            get { return BusIdValue; }
            set { BusIdValue = string.IsNullOrWhiteSpace(value) ? "master" : value; }
        }

        /// <summary>
        /// Gets or sets the linear gain multiplier applied to playback.
        /// </summary>
        public float Gain {
            get { return GainValue; }
            set { GainValue = value; }
        }

        /// <summary>
        /// Gets the backend-owned voice identifier for the most recent automatic playback, or -1 when idle.
        /// </summary>
        public int ActiveVoiceId => ActiveVoiceIdValue;

        /// <summary>
        /// Starts authored playback when the component is attached to an enabled entity.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentAdded(Entity entity) {
            base.ComponentAdded(entity);
            TryPlayConfiguredClip();
        }

        /// <summary>
        /// Rechecks automatic playback after hierarchy initialization so scene-load flows can start audio once every component is materialized.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentInitialized(Entity entity) {
            base.ComponentInitialized(entity);
            TryPlayConfiguredClip();
        }

        /// <summary>
        /// Stops any active voice when the component is detached.
        /// </summary>
        /// <param name="entity">Owning entity.</param>
        public override void ComponentRemoved(Entity entity) {
            base.ComponentRemoved(entity);
            Stop();
        }

        /// <summary>
        /// Starts playback immediately using the current clip and authored playback settings.
        /// </summary>
        /// <returns>Backend-owned voice identifier.</returns>
        public int Play() {
            if (ClipValue == null) {
                throw new InvalidOperationException("AudioSourceComponent requires one Clip asset before playback can begin.");
            }

            AudioManager audioManager = OwnerCore?.AudioManager;
            if (audioManager == null) {
                return -1;
            }

            ActiveVoiceIdValue = audioManager.Play(ClipValue, new AudioPlaybackRequest {
                BusId = BusIdValue,
                Loop = LoopValue || ClipValue.DefaultLoop,
                Gain = GainValue,
                VoiceParameters = VoiceParametersValue == null ? null : PrepareVoiceParameters(ClipValue.DefaultLoop)
            });
            ActiveUsesBlockPlayback = VoiceParametersValue != null;
            ActiveClipDefaultLoop = ClipValue.DefaultLoop;
            return ActiveVoiceIdValue;
        }

        /// <summary>Updates opted-in 2D/3D voices in place; completion during a block retires the handle without swallowing invalid configuration errors.</summary>
        public override void Update() {
            if (!ActiveUsesBlockPlayback || ActiveVoiceIdValue < 0) { return; }
            AudioManager manager = OwnerCore?.AudioManager;
            if (manager != null && !manager.TrySetVoiceParameters(ActiveVoiceIdValue, PrepareVoiceParameters(ActiveClipDefaultLoop))) {
                ActiveVoiceIdValue = -1;
                ActiveUsesBlockPlayback = false;
            }
        }

        /// <summary>Creates an explicit listener from an entity's composed world pose. Reflects Z consistently with emitters so the engine camera's -Z forward does not mirror left/right.</summary>
        public static audio.blocks.AudioListenerPose CreateListenerPose(Entity entity) {
            if (entity == null) { throw new ArgumentNullException(nameof(entity)); }
            float3 forward = float4.RotateVector(new float3(0, 0, -1), entity.Orientation);
            float3 up = float4.RotateVector(new float3(0, 1, 0), entity.Orientation);
            return new audio.blocks.AudioListenerPose(ToAudioPoint(entity.Position), ToAudioPoint(forward), ToAudioPoint(up));
        }

        /// <summary>Copies mutable controls into reusable storage and resolves the current composed entity position.</summary>
        audio.blocks.AudioVoiceParameters PrepareVoiceParameters(bool defaultLoop) {
            if (EffectiveVoiceParameters == null) { EffectiveVoiceParameters = new audio.blocks.AudioVoiceParameters(); }
            EffectiveVoiceParameters.CopyFrom(VoiceParametersValue);
            EffectiveVoiceParameters.BusId = BusIdValue;
            EffectiveVoiceParameters.Gain = GainValue;
            EffectiveVoiceParameters.Loop = LoopValue || defaultLoop;
            if (EffectiveVoiceParameters.Spatial) {
                if (Parent == null) { throw new InvalidOperationException("Spatial audio requires an attached entity."); }
                EffectiveVoiceParameters.Position = ToAudioPoint(Parent.Position);
            }
            EffectiveVoiceParameters.Validate();
            return EffectiveVoiceParameters;
        }

        /// <summary>Converts the engine's world coordinates to the block mixer's +Z-forward basis at the explicit float PCM boundary.</summary>
        static audio.blocks.AudioPoint3 ToAudioPoint(float3 value) {
            return new audio.blocks.AudioPoint3((float)value.X, (float)value.Y, -(float)value.Z);
        }

        /// <summary>
        /// Stops the current playback voice when one is active.
        /// </summary>
        public void Stop() {
            if (ActiveVoiceIdValue < 0) {
                return;
            }

            AudioManager audioManager = OwnerCore?.AudioManager;
            if (audioManager != null) {
                audioManager.Stop(ActiveVoiceIdValue);
            }

            ActiveVoiceIdValue = -1;
            ActiveUsesBlockPlayback = false;
        }

        /// <summary>
        /// Starts authored playback exactly once when the component is configured for automatic playback.
        /// </summary>
        void TryPlayConfiguredClip() {
            if (!PlayOnStartValue || ClipValue == null || ActiveVoiceIdValue >= 0) {
                return;
            }

            Play();
        }
    }
}
