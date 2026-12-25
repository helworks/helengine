namespace helengine.audio.blocks {
    /// <summary>Observes one segment without assuming that reading samples means they have reached the output clock.</summary>
    public interface IAudioBlockOutputProgress {
        /// <summary>Whether this observation still belongs to an open output stream.</summary>
        bool OutputActive { get; }
        /// <summary>Whether the adapter observed an active presentation clock for this sample.</summary>
        bool DeviceClockAvailable { get; }
        /// <summary>Fixes the last required output frame at the first empty-queue observation using this adapter's buffering policy.</summary>
        long GetDrainTarget();
        /// <summary>Checks the current observation against a fixed target from the same session, without moving that target.</summary>
        bool HasPresented(long target);
    }
}
