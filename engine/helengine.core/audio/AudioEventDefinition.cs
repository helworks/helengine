namespace helengine {
    /// <summary>Resolved game-owned event asset and playback defaults. Event registration snapshots the request.</summary>
    public sealed class AudioEventDefinition {
        /// <summary>Initializes one resolved event with explicit asset and request.</summary>
        public AudioEventDefinition(AudioAsset asset, AudioPlaybackRequest request) {
            Asset = asset ?? throw new ArgumentNullException(nameof(asset));
            Request = request ?? throw new ArgumentNullException(nameof(request));
        }
        /// <summary>Resolved event content; no file or game convention is imposed by the manager.</summary>
        public AudioAsset Asset { get; }
        /// <summary>Playback defaults snapshotted when registering the event.</summary>
        public AudioPlaybackRequest Request { get; }
    }
}
