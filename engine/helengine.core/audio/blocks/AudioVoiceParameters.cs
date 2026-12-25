namespace helengine.audio.blocks {
    /// <summary>Describes one mono PCM voice. The mixer snapshots values and never retains this mutable object.</summary>
    public sealed class AudioVoiceParameters {
        /// <summary>Target volume group; master always multiplies all groups.</summary>
        public string BusId { get; set; } = "master";
        /// <summary>Finite nonnegative source gain; values above unity preserve authored amplification.</summary>
        public float Gain { get; set; } = 1f;
        /// <summary>Whether the complete source repeats after reaching its last frame.</summary>
        public bool Loop { get; set; }
        /// <summary>Initial mono frame offset; only Play uses this value. Use SeekVoice to move an existing cursor.</summary>
        public int StartFrame { get; set; }
        /// <summary>Whether position relative to the listener determines speaker routing.</summary>
        public bool Spatial { get; set; }
        /// <summary>World-space source location in the listener's units.</summary>
        public AudioPoint3 Position { get; set; }
        /// <summary>Whether the mixer applies linear distance rolloff; disable for game-owned attenuation rules.</summary>
        public bool DistanceAttenuation { get; set; } = true;
        /// <summary>Distance at which attenuation begins.</summary>
        public float MinDistance { get; set; } = 1f;
        /// <summary>Distance at which the voice becomes silent; must exceed MinDistance.</summary>
        public float MaxDistance { get; set; } = 100f;
        /// <summary>2D stereo pan in [-1,1]; spatial voices derive pan from position.</summary>
        public float Pan { get; set; }
        /// <summary>Copies a parameter snapshot into existing storage without allocation.</summary>
        public void CopyFrom(AudioVoiceParameters source) {
            if (source == null) { throw new ArgumentNullException(nameof(source)); }
            BusId = source.BusId; Gain = source.Gain; Loop = source.Loop; StartFrame = source.StartFrame;
            Spatial = source.Spatial; Position = source.Position; DistanceAttenuation = source.DistanceAttenuation;
            MinDistance = source.MinDistance; MaxDistance = source.MaxDistance; Pan = source.Pan;
        }
        /// <summary>Rejects invalid or ambiguous routing before any state is changed.</summary>
        public void Validate() {
            AudioSpatializer.ValidateVoiceGain(Gain);
            if (string.IsNullOrWhiteSpace(BusId)) { throw new ArgumentException("A bus identifier is required.", nameof(BusId)); }
            if (!float.IsFinite(Pan) || Pan < -1f || Pan > 1f) { throw new ArgumentOutOfRangeException(nameof(Pan)); }
            if (!float.IsFinite(MinDistance) || !float.IsFinite(MaxDistance) || MinDistance < 0f || MaxDistance <= MinDistance) { throw new ArgumentOutOfRangeException(nameof(MaxDistance)); }
            if (StartFrame < 0) { throw new ArgumentOutOfRangeException(nameof(StartFrame)); }
        }
    }
}
