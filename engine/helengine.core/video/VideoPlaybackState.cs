namespace helengine {
    /// <summary>Describes the observable lifecycle of one platform video stream.</summary>
    public enum VideoPlaybackState {
        /// <summary>No stream has been opened.</summary>
        Closed,
        /// <summary>The stream is open and ready for Play.</summary>
        Ready,
        /// <summary>The stream is advancing its audio and video clocks.</summary>
        Playing,
        /// <summary>Playback is paused at the current position.</summary>
        Paused,
        /// <summary>Playback was explicitly stopped and rewound.</summary>
        Stopped,
        /// <summary>A non-looping stream reached its natural end.</summary>
        Finished,
        /// <summary>The stream failed; Error contains the backend diagnostic.</summary>
        Faulted
    }
}
