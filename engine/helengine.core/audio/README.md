# Audio control and mono block mixing

## Existing AudioSourceComponent API

`AudioSourceComponent.VoiceParameters` defaults to null, preserving existing legacy playback and stereo clips. Set it to `new AudioVoiceParameters { Spatial = false, Pan = ... }` to opt into mono block playback in 2D, or use `Spatial = true` for a world-positioned emitter. Source BusId, Gain and Loop remain the controls for this component; matching parameter fields are overwritten from them. The currently playing clip's DefaultLoop is retained until the next Play even if the authored Clip reference changes. Stop before switching between legacy and block routing; Spatial, Pan, distance settings and normal source controls can change live inside the opted-in route. Block playback still requires a backend configured with a shared mixer and validated mono PCM at that mixer rate.

Each opted-in Update snapshots controls into reusable storage and uses the entity's composed `Parent.Position`, including ancestor translation, rotation and scale. It does not use LocalPosition. Updates preserve the source cursor, including during bus pause. `TrySetVoiceParameters` atomically updates a still-active mixer voice; completion returns false and retires the component handle. Invalid parameters still throw, and the existing SetVoiceParameters method remains strict. The engine update thread owns component controls; the mixer serializes the atomic update against the audio render callback.

Configure an explicit listener; the component never chooses a scene camera automatically:

```csharp
core.AudioManager.SetListener(AudioSourceComponent.CreateListenerPose(cameraEntity));
source.VoiceParameters = new helengine.audio.blocks.AudioVoiceParameters {
    Spatial = true,
    MinDistance = 1f,
    MaxDistance = 100f
};
source.Play();
```

`cameraEntity` may be the existing CameraComponent's Parent. Call SetListener again after listener movement/orientation changes. CreateListenerPose uses the entity's composed Position and Orientation, rotates the engine camera's canonical -Z forward and +Y up, and reflects Z for position and both directions. Emitters use the same `(x,y,z) -> (x,y,-z)` conversion. The listener constructor normalizes and orthogonalizes orientation; this shared conversion preserves left/right in the mixer's +Z-forward basis, including parented/rotated cameras. Source positions must not be preconverted by game code. CreateListenerPose constructs an immutable pose and allocates on each call; zero-allocation claims cover warmed source Update and mixer rendering, not this pose factory.

Device-free tests compile the actual Entity/Core/Camera math with the candidate files. They check composed parent transforms, normalized listener direction and audible left/right with scaled/rotated parents, live controls during pause, completion before manager maintenance, 2D/3D source updates with zero warmed allocation, unchanged legacy requests and clip-reference changes. No editor or scene architecture change is required.

The existing `IAudioBackend` and `ISeekableAudioBackend` contracts remain unchanged. `AudioPlaybackRequest.VoiceParameters == null` selects legacy playback, including legacy stereo assets. An explicitly configured `ISpatialAudioBackend` supports listener changes and live parameter updates. `SupportsSpatial` describes the configured backend instance, rather than merely its type. Unsupported spatial work throws before starting a voice.

`AudioManager.RegisterEvent` stores a resolved asset and snapshots playback defaults; `PlayEvent` starts them by a case-insensitive event name. There is no dependency on a game, package reader, asset naming convention, or random selection policy. At start, request BusId/Gain/Loop/StartOffsetSeconds take precedence over corresponding VoiceParameters values. A subsequent `SetVoiceParameters` replaces complete voice parameters without changing the cursor; `StartFrame` is start-only. Use the block mixer's `SeekVoice` to move an active mono cursor. Event registration and playback can allocate; the steady block mixer and existing-bus parameter updates do not allocate.

## Source-linkable block API

All files in `blocks` use only the runtime library and the namespace `helengine.audio.blocks`. They can be linked into a consumer with a frozen SDK without referencing the current Core assembly. `IAudioBlockSource` exposes SampleRate, ChannelCount, ChannelMask and Render(float[] interleaved, int offset, int frameCount). Offset counts scalar samples; frameCount counts frames. Render overwrites only the specified range.

`AudioBlockMixer.Play(short[] monoPcm, AudioVoiceParameters)` borrows nonempty **mono PCM16 at the mixer's exact sample rate**. The caller validates source rate, encoding and channel metadata. No decoder, resampler or implicit stereo-to-mono conversion is provided. The caller retains ownership and keeps the source immutable while rendering; reusing a mutable source buffer requires external serialization with the render callback. Mixer controls and rendering are internally serialized. No physical device is opened by these classes.

The constructor preallocates voice slots and per-channel storage. Existing-bus control updates and Render have no steady-state managed allocation. Creating a new bus is a control-path allocation. The render callback takes a lock: this is bounded storage, not a lock-free realtime guarantee. No console performance claim is made from host allocation tests.

## Coordinates, attenuation and matrices

Default coordinates are +X right, +Y up and +Z forward. Listener construction normalizes forward and orthogonalizes up; zero or parallel directions are rejected. Source and listener positions accept only finite components. Coincident sources and sources directly overhead use centered front routing. Elevation is not rendered as height channels.

With `DistanceAttenuation=true`, gain is unchanged through MinDistance, decreases linearly to zero at MaxDistance, and stays zero beyond it. Set false when the game's own rules already calculate distance attenuation. This generic linear rule is not asserted to match any original game. Orientation changes, voice movement and gain updates take effect at the next block without restarting playback. This version does not smooth abrupt changes, simulate Doppler, occlusion or room effects.

Stereo uses equal-power left/right gains sqrt((1-pan)/2), sqrt((1+pan)/2). StereoEconomy uses linear (1-pan)/2, (1+pan)/2. Spatial pan is the listener-relative right component of the normalized direction. Nonspatial voices use explicit Pan. StereoEconomy is the initial PS1/N64 profile choice; this does not modify console drivers, require per-clip stereo pairs on N64, or alter PS1 bank reservations.

Surround51 uses FL FR FC LFE BL BR, mask 0x3F, with full-range speaker azimuths -30,+30,0,-110,+110 degrees. Surround71 adds SL SR after BR, mask 0x63F, with back angles -150,+150 and side angles -90,+90. Adjacent speakers on the horizontal angular ring receive cosine/sine equal-power interpolation. LFE remains zero; no synthetic bass is generated. Nonspatial and coincident voices use FL/FR only. A device layout is separate from the mono source channel count. Surround is an engine capability and is not attributed to original Doom audio.

Voice gain is finite and nonnegative, preserving authored amplification above unity. Bus gains are finite in [0,1]. Master gain multiplies every voice once, and master pause freezes all cursors. Group pause freezes only that group's cursors. Gain updates during pause are retained. Loop wraps the complete source; start/seek beyond its end clamps to end, so nonlooping playback finishes and looping playback wraps on the next render. Stale voice updates and exhausted capacity fail explicitly; repeated Stop is harmless.

PCM has an explicit float input/output gain contract, independent of configurable scene arithmetic. A fixed double[8] accumulator prevents overflow while summing up to 4096 voices even with float.MaxValue gain. Saturation happens once on each final output sample, preserving cancellation before clipping. Output remains finite in [-1,1].

## Verification and limits

`AudioBlockMixerTests` and `AudioEventTests` use synthetic PCM and device-free backend doubles. They cover 2/6/8 speaker mapping, 1083 angular samples, listener rotation, movement, coincidence, finite extreme distances/gains, amplification and cancellation before clipping, pause, loop, seek, offsets, bounds, capacity, event snapshot semantics, optional capability rejection, and zero managed bytes across 1000 warmed Render/SetVoiceParameters pairs. The unchanged three AudioStartOffsetTests are also run.

Use helengine.core.tests for mixer, event, listener and component regressions. Use helengine.core.windows.tests for the queue, output provider, resampling and backend. The Core tests run with synthetic PCM and exercise update races, the world transform of parented entities and the camera's negative Z convention. The desktop SDK also exposes the stereo economy profile for CPU checks. Native code generation and PS1/N64 playback require platform-specific verification. A device probe checks Windows format negotiation independently of playback.\n
