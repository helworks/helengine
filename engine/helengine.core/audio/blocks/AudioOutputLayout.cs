namespace helengine.audio.blocks {
    /// <summary>Defines output speakers independently of the channel count of a source clip.</summary>
    public enum AudioOutputLayout {
        /// <summary>Equal-power front left and front right output.</summary>
        Stereo,
        /// <summary>Linear stereo panning intended as the initial economical console profile.</summary>
        StereoEconomy,
        /// <summary>FL, FR, FC, LFE, BL, BR in Windows channel-mask order.</summary>
        Surround51,
        /// <summary>FL, FR, FC, LFE, BL, BR, SL, SR in Windows channel-mask order.</summary>
        Surround71
    }
}
