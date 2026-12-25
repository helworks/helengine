namespace helengine.audio.blocks {
    /// <summary>Computes explicit speaker matrices with no device, asset, or scene dependency.</summary>
    public static class AudioSpatializer {
        /// <summary>Returns the output channel count or rejects an unknown layout.</summary>
        public static int GetChannelCount(AudioOutputLayout layout) {
            return layout switch { AudioOutputLayout.Stereo => 2, AudioOutputLayout.StereoEconomy => 2, AudioOutputLayout.Surround51 => 6, AudioOutputLayout.Surround71 => 8, _ => throw new ArgumentOutOfRangeException(nameof(layout)) };
        }
        /// <summary>Returns the explicit speaker mask in interleaved output order.</summary>
        public static int GetChannelMask(AudioOutputLayout layout) {
            int count = GetChannelCount(layout);
            return count == 2 ? 3 : count == 6 ? 0x3f : 0x63f;
        }
        /// <summary>Writes voice gains only, before bus gain. LFE is always silent; no synthetic bass is generated.</summary>
        public static void CalculateGains(AudioOutputLayout layout, AudioListenerPose listener, AudioVoiceParameters voice, float[] gains, int offset) {
            int count = GetChannelCount(layout);
            if (listener == null) { throw new ArgumentNullException(nameof(listener)); }
            if (voice == null) { throw new ArgumentNullException(nameof(voice)); }
            voice.Validate();
            if (gains == null || offset < 0 || offset > gains.Length - count) { throw new ArgumentOutOfRangeException(nameof(offset)); }
            Array.Clear(gains, offset, count);
            float pan = voice.Pan;
            float gain = voice.Gain;
            float azimuth = 0f;
            bool directional = false;
            if (voice.Spatial) {
                // Scaling before normalization avoids overflow even for opposite finite float positions.
                float scale = MathF.Max(1f, MathF.Max(MaxAbs(voice.Position), MaxAbs(listener.Position)));
                AudioPoint3 delta = new AudioPoint3(voice.Position.X / scale - listener.Position.X / scale, voice.Position.Y / scale - listener.Position.Y / scale, voice.Position.Z / scale - listener.Position.Z / scale);
                float length = MathF.Sqrt(Dot(delta, delta));
                float distance = length * scale;
                if (voice.DistanceAttenuation) {
                    gain *= distance >= voice.MaxDistance ? 0f : distance <= voice.MinDistance ? 1f : (voice.MaxDistance - distance) / (voice.MaxDistance - voice.MinDistance);
                }
                if (length > 0f) {
                    float right = Dot(delta, listener.Right) / length;
                    float front = Dot(delta, listener.Forward) / length;
                    pan = Math.Clamp(right, -1f, 1f);
                    if (count > 2 && MathF.Abs(right) + MathF.Abs(front) > 0.000001f) {
                        azimuth = MathF.Atan2(right, front);
                        directional = true;
                    }
                } else { pan = 0f; }
            }
            if (count == 2 || !voice.Spatial || !directional) {
                if (layout == AudioOutputLayout.StereoEconomy) {
                    gains[offset] = gain * ((1f - pan) * .5f);
                    gains[offset + 1] = gain * ((1f + pan) * .5f);
                } else {
                    gains[offset] = gain * MathF.Sqrt((1f - pan) * .5f);
                    gains[offset + 1] = gain * MathF.Sqrt((1f + pan) * .5f);
                }
                return;
            }
            // Angular interpolation between adjacent full-range speakers. Rear wrap is explicit.
            float angle = azimuth * (180f / MathF.PI);
            int speakerCount = count == 6 ? 5 : 7;
            for (int index = 0; index < speakerCount; index++) {
                float first = SpeakerAngle(count, index);
                float second = index == speakerCount - 1 ? SpeakerAngle(count, 0) + 360f : SpeakerAngle(count, index + 1);
                float wrapped = angle < first ? angle + 360f : angle;
                if (wrapped < first || wrapped > second) { continue; }
                float t = (wrapped - first) / (second - first);
                gains[offset + SpeakerIndex(count, index)] = gain * MathF.Max(0f, MathF.Cos(t * MathF.PI * .5f));
                gains[offset + SpeakerIndex(count, (index + 1) % speakerCount)] = gain * MathF.Max(0f, MathF.Sin(t * MathF.PI * .5f));
                return;
            }
        }
        /// <summary>Rejects a nonfinite or out-of-range linear gain rather than poisoning a mix.</summary>
        public static void ValidateGain(float gain) {
            if (!float.IsFinite(gain) || gain < 0f || gain > 1f) { throw new ArgumentOutOfRangeException(nameof(gain)); }
        }
        /// <summary>Preserves finite authored amplification while rejecting nonfinite or negative source gain.</summary>
        public static void ValidateVoiceGain(float gain) {
            if (!float.IsFinite(gain) || gain < 0f) { throw new ArgumentOutOfRangeException(nameof(gain)); }
        }
        /// <summary>Normalizes a finite nonzero direction with overflow-resistant scaling.</summary>
        public static AudioPoint3 Normalize(AudioPoint3 value) {
            float scale = MaxAbs(value);
            if (scale == 0f) { throw new ArgumentException("Orientation must be nonzero.", nameof(value)); }
            AudioPoint3 scaled = new AudioPoint3(value.X / scale, value.Y / scale, value.Z / scale);
            float length = MathF.Sqrt(Dot(scaled, scaled));
            return new AudioPoint3(scaled.X / length, scaled.Y / length, scaled.Z / length);
        }
        /// <summary>Computes a cross product for orientation construction.</summary>
        public static AudioPoint3 Cross(AudioPoint3 a, AudioPoint3 b) {
            a = Normalize(a); b = Normalize(b);
            return new AudioPoint3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }
        /// <summary>Computes a dot product of scaled or normalized vectors.</summary>
        static float Dot(AudioPoint3 a, AudioPoint3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        /// <summary>Finds a safe common scale for a vector.</summary>
        static float MaxAbs(AudioPoint3 value) { return MathF.Max(MathF.Abs(value.X), MathF.Max(MathF.Abs(value.Y), MathF.Abs(value.Z))); }
        /// <summary>Returns counterclockwise speaker-ring angles in degrees from forward.</summary>
        static float SpeakerAngle(int count, int index) {
            if (count == 6) { return index switch { 0 => -110f, 1 => -30f, 2 => 0f, 3 => 30f, _ => 110f }; }
            return index switch { 0 => -150f, 1 => -90f, 2 => -30f, 3 => 0f, 4 => 30f, 5 => 90f, _ => 150f };
        }
        /// <summary>Maps the angular ring to FL FR FC LFE BL BR SL SR interleaving.</summary>
        static int SpeakerIndex(int count, int index) {
            if (count == 6) { return index switch { 0 => 4, 1 => 0, 2 => 2, 3 => 1, _ => 5 }; }
            return index switch { 0 => 4, 1 => 6, 2 => 0, 3 => 2, 4 => 1, 5 => 7, _ => 5 };
        }
    }
}
