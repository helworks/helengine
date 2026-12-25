using System.Runtime.InteropServices;
using NAudio.Wave;
using helengine.audio.blocks;

namespace helengine {
    /// <summary>Builds explicit Windows float PCM formats without allowing NAudio's default eight-channel mask.</summary>
    public static class WindowsAudioBlockFormat {
        /// <summary>Validates supported speaker orders and constructs WAVEFORMATEXTENSIBLE with the source mask.</summary>
        public static WaveFormatExtensible Create(IAudioBlockSource source, int outputSampleRate = 0) {
            AudioBlockFormat.Validate(source);
            int rate = outputSampleRate == 0 ? source.SampleRate : outputSampleRate;
            if (rate < 8000 || rate > 192000) { throw new ArgumentOutOfRangeException(nameof(outputSampleRate)); }
            IntPtr pointer = WaveFormat.MarshalToPtr(new WaveFormatExtensible(rate, 32, source.ChannelCount));
            try {
                Marshal.WriteInt32(pointer, 20, source.ChannelMask);
                return (WaveFormatExtensible)WaveFormat.MarshalFromPtr(pointer);
            } finally {
                Marshal.FreeHGlobal(pointer);
            }
        }

        /// <summary>Returns the serialized mask, accepting the implicit canonical mono/stereo order only for ordinary PCM.</summary>
        public static int GetChannelMask(WaveFormat format) {
            ArgumentNullException.ThrowIfNull(format);
            if (format is WaveFormatExtensible) {
                IntPtr pointer = WaveFormat.MarshalToPtr(format);
                try {
                    return Marshal.ReadInt32(pointer, 20);
                } finally {
                    Marshal.FreeHGlobal(pointer);
                }
            }
            return format.Channels == 2 ? 3 : format.Channels == 1 ? 4 : 0;
        }

        /// <summary>Requires a known endpoint layout identical to the requested order; device acceptance alone can hide remixing.</summary>
        public static bool IsExactLayout(WaveFormat requested, WaveFormat endpoint) {
            return requested.Channels == endpoint.Channels && GetChannelMask(requested) != 0
                && GetChannelMask(requested) == GetChannelMask(endpoint);
        }
    }
}
