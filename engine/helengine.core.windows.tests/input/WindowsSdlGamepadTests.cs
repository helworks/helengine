namespace helengine.core.windows.tests.input {
    /// <summary>Checks controller routing, lifetime and frame retention without opening an SDL device.</summary>
    public sealed class WindowsSdlGamepadTests {
        /// <summary>Maps the fifteen original SDL button codes to the engine's portable button order.</summary>
        [Fact]
        public void KeepsKeyboardMouseButtonsAndAxesInOneFrame() {
            InputGamepadButton[] expected = [
                InputGamepadButton.South, InputGamepadButton.East, InputGamepadButton.West, InputGamepadButton.North,
                InputGamepadButton.Select, InputGamepadButton.Home, InputGamepadButton.Start, InputGamepadButton.LeftStick,
                InputGamepadButton.RightStick, InputGamepadButton.LeftShoulder, InputGamepadButton.RightShoulder,
                InputGamepadButton.DPadUp, InputGamepadButton.DPadDown, InputGamepadButton.DPadLeft, InputGamepadButton.DPadRight
            ];
            ControllerFrames host = new ControllerFrames();
            new short[] { short.MinValue, short.MaxValue, -198, 145, 1000, 32123 }.CopyTo(host.Axes, 0);
            using WindowsSdlGamepadBackend backend = new WindowsSdlGamepadBackend(host, host);
            for (int i = 0; i < expected.Length; i++) {
                host.Buttons = 1u << i;
                InputFrameState frame = backend.CaptureFrame();
                Assert.True(frame.Keyboard.IsKeyDown(Keys.E));
                Assert.Equal(13, frame.Mouse.X);
                Assert.Equal(1, frame.GamepadCount);
                InputGamepadState pad = frame.Gamepads[0];
                Assert.True(pad.Connected);
                Assert.Equal(1UL << (int)expected[i], pad.Buttons);
                Assert.Equal(host.Axes, new short[] { pad.LeftStickX, pad.LeftStickY, pad.RightStickX,
                    pad.RightStickY, pad.LeftTrigger, pad.RightTrigger });
            }
            Assert.Equal(1, host.Opens);
        }

        /// <summary>Double buffering keeps previous button state alive through disconnection, reconnection and focus loss.</summary>
        [Fact]
        public void RetainsThePreviousFrameAndReleasesEachDeviceOnce() {
            ControllerFrames host = new ControllerFrames { Buttons = 1 };
            WindowsSdlGamepadBackend backend = new WindowsSdlGamepadBackend(host, host);
            InputFrameState first = backend.CaptureFrame();
            host.Buttons = 0;
            Assert.Equal(0UL, backend.CaptureFrame().Gamepads[0].Buttons);
            Assert.Equal(1UL, first.Gamepads[0].Buttons);
            host.Connected = false;
            Assert.Equal(0, backend.CaptureFrame().GamepadCount);
            Assert.Equal(1, host.Closes);
            host.Connected = true;
            host.IsForegroundActive = false;
            Assert.False(backend.IsForegroundActive);
            Assert.Equal(0, backend.CaptureFrame().GamepadCount);
            Assert.Equal(3, host.Pumps);
            backend.ReceiveInputInBackground = true;
            Assert.True(host.ReceiveInputInBackground);
            Assert.Equal(1, backend.CaptureFrame().GamepadCount);
            backend.Dispose();
            backend.Dispose();
            Assert.Throws<ObjectDisposedException>(() => backend.CaptureFrame());
            Assert.Equal(2, host.Closes);
            Assert.Equal(2, host.Opens);
            Assert.Equal(1, host.Initializations);
            Assert.Equal(1, host.Shutdowns);
        }

        /// <summary>A failed open retains the failure and still releases the acquired subsystem reference.</summary>
        [Fact]
        public void ReportsAnOpenErrorWithoutLeakingTheSubsystem() {
            ControllerFrames host = new ControllerFrames { FailOpen = true };
            using (WindowsSdlGamepadBackend backend = new WindowsSdlGamepadBackend(host, host)) {
                Assert.Throws<IOException>(() => backend.CaptureFrame());
            }
            Assert.Equal(0, host.Closes);
            Assert.Equal(1, host.Shutdowns);
        }
    }
}
