namespace helengine.audio.blocks {
    /// <summary>Preallocated mutable voice slot owned exclusively by an AudioBlockMixer.</summary>
    sealed class AudioBlockVoice {
        /// <summary>Unique active identifier, or zero for an unused slot.</summary>
        public int Id;
        /// <summary>Borrowed mono PCM16 source at mixer sample rate; caller keeps it alive and immutable while playing.</summary>
        public short[] Samples;
        /// <summary>Current sample-frame cursor.</summary>
        public int Cursor;
        /// <summary>Reusable copied voice parameters.</summary>
        public readonly AudioVoiceParameters Parameters = new AudioVoiceParameters();
        /// <summary>Reusable matrix with capacity for every supported output layout.</summary>
        public readonly float[] Gains = new float[8];
        /// <summary>Effective bus gain cached at the beginning of each block; negative means paused.</summary>
        public float BusGain;
    }
}
