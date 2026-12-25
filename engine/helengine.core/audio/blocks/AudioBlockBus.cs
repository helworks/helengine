namespace helengine.audio.blocks {
    /// <summary>Volume and cursor-freezing pause state for a mixer-owned bus.</summary>
    sealed class AudioBlockBus {
        /// <summary>Linear volume multiplier.</summary>
        public float Gain = 1f;
        /// <summary>Whether voices routed to this group hold their cursor.</summary>
        public bool Paused;
    }
}
