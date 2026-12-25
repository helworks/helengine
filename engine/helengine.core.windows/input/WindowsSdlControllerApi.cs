using System.Runtime.InteropServices;

namespace helengine {
    /// <summary>Translates SDL2's controller API into the handle operations used by the Windows input adapter.</summary>
    sealed class WindowsSdlControllerApi : IWindowsSdlControllerApi {
        /// <summary>Requests only the controller subsystem so the host retains ownership of audio and video.</summary>
        const uint GameController = 0x2000;

        /// <summary>Increments the subsystem reference count for this adapter.</summary>
        public void Initialize() {
            if (SDL_InitSubSystem(GameController) != 0) { throw Failure("initialize game controllers"); }
        }
        /// <summary>Releases one subsystem reference without shutting down SDL globally.</summary>
        public void Shutdown() { SDL_QuitSubSystem(GameController); }

        /// <summary>Updates device connections and populates controller state for the owner frame.</summary>
        public void Pump() {
            SDL_PumpEvents();
            SDL_GameControllerUpdate();
        }

        /// <summary>Skips unrecognized joysticks, preserving an actual open error if no supported device opens.</summary>
        public IntPtr OpenFirst() {
            int count = SDL_NumJoysticks();
            if (count < 0) { throw Failure("enumerate controllers"); }
            IOException error = null;
            for (int i = 0; i < count; i++) {
                if (SDL_IsGameController(i) == 0) { continue; }
                IntPtr candidate = SDL_GameControllerOpen(i);
                if (candidate != IntPtr.Zero) { return candidate; }
                error = Failure($"open controller {i}");
            }
            if (error != null) { throw error; }
            return IntPtr.Zero;
        }

        /// <summary>Checks the connection before reading a retained handle.</summary>
        public bool Attached(IntPtr controller) => SDL_GameControllerGetAttached(controller) != 0;
        /// <summary>Releases a controller handle on the same input thread that acquired it.</summary>
        public void Close(IntPtr controller) { SDL_GameControllerClose(controller); }
        /// <summary>Converts SDL's button byte to its logical pressed state.</summary>
        public bool Button(IntPtr controller, int index) => SDL_GameControllerGetButton(controller, index) != 0;
        /// <summary>Returns the full signed value so gameplay owns dead zones and inversion.</summary>
        public short Axis(IntPtr controller, int index) => SDL_GameControllerGetAxis(controller, index);

        /// <summary>Copies SDL's error before another call can change the thread-local message.</summary>
        static IOException Failure(string operation) {
            return new IOException($"SDL2 could not {operation}: {Marshal.PtrToStringUTF8(SDL_GetError())}");
        }

        /// <summary>Increments the SDL subsystem reference count.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern int SDL_InitSubSystem(uint flags);
        /// <summary>Decrements the SDL subsystem reference count.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern void SDL_QuitSubSystem(uint flags);
        /// <summary>Processes pending input device changes on the window thread.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern void SDL_PumpEvents();
        /// <summary>Returns the number of attached joysticks or a negative error code.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern int SDL_NumJoysticks();
        /// <summary>Identifies joysticks with a standard SDL game controller mapping.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern int SDL_IsGameController(int index);
        /// <summary>Opens a mapped controller by its current device index.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr SDL_GameControllerOpen(int index);
        /// <summary>Releases an opened controller handle.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern void SDL_GameControllerClose(IntPtr controller);
        /// <summary>Reports whether an opened controller remains attached.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern int SDL_GameControllerGetAttached(IntPtr controller);
        /// <summary>Refreshes all controller states for polling.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern void SDL_GameControllerUpdate();
        /// <summary>Reads an unfiltered controller axis.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern short SDL_GameControllerGetAxis(IntPtr controller, int axis);
        /// <summary>Reads a physical controller button.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern byte SDL_GameControllerGetButton(IntPtr controller, int button);
        /// <summary>Returns SDL's current UTF-8 error string.</summary>
        [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr SDL_GetError();
    }
}
