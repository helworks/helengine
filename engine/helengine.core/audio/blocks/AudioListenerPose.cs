namespace helengine.audio.blocks {
    /// <summary>Immutable listener pose with normalized orthogonal orientation, independent of scene transforms.</summary>
    public sealed class AudioListenerPose {
        /// <summary>Builds a listener from finite nonzero, nonparallel forward and up vectors.</summary>
        public AudioListenerPose(AudioPoint3 position, AudioPoint3 forward, AudioPoint3 up) {
            Position = position;
            Forward = AudioSpatializer.Normalize(forward);
            Right = AudioSpatializer.Normalize(AudioSpatializer.Cross(up, Forward));
            Up = AudioSpatializer.Cross(Forward, Right);
        }
        /// <summary>World-space listener location.</summary>
        public AudioPoint3 Position { get; }
        /// <summary>Normalized forward direction.</summary>
        public AudioPoint3 Forward { get; }
        /// <summary>Normalized orthogonal up direction.</summary>
        public AudioPoint3 Up { get; }
        /// <summary>Normalized orthogonal right direction.</summary>
        public AudioPoint3 Right { get; }
    }
}
