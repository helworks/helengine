using System;
using System.Runtime.Intrinsics;
using SharpDX;
using SharpDX.Direct3D9;

namespace helengine.directx9;

/// <summary>Owns a windowed Direct3D 9 HAL device, its depth buffer and presentation lifecycle.</summary>
public sealed class DirectX9Surface : IDisposable {
    /// <summary>Keeps the Direct3D factory alive while device resources exist.</summary>
    readonly Direct3D Factory;
    /// <summary>Reused to restore the original window dimensions after a lost device.</summary>
    readonly PresentParameters Parameters;

    /// <summary>Requires a real window, hardware vertex processing and Shader Model 3 hardware.</summary>
    public DirectX9Surface(IntPtr hwnd, int width, int height) {
        if (hwnd == IntPtr.Zero || width < 1 || height < 1) throw new ArgumentException("Invalid D3D9 window.");
        Parameters = new PresentParameters(width, height) {
            DeviceWindowHandle = hwnd, Windowed = true, SwapEffect = SwapEffect.Discard,
            BackBufferFormat = Format.Unknown, BackBufferCount = 1,
            EnableAutoDepthStencil = true, AutoDepthStencilFormat = Format.D24S8,
            PresentationInterval = PresentInterval.Immediate
        };
        Factory = new Direct3D();
        try {
            Device = new Device(Factory, 0, DeviceType.Hardware, hwnd,
                CreateFlags.HardwareVertexProcessing | CreateFlags.FpuPreserve, Parameters);
            AdapterName = Factory.GetAdapterIdentifier(Device.CreationParameters.AdapterOrdinal).Description.TrimEnd('\0', ' ');
            if (string.IsNullOrWhiteSpace(AdapterName)) throw new System.IO.InvalidDataException("D3D9 adapter has no description.");
            if (Device.Capabilities.VertexShaderVersion.Major < 3 || Device.Capabilities.PixelShaderVersion.Major < 3)
                throw new NotSupportedException("Direct3D 9.0c requires Shader Model 3 for this renderer.");
        } catch {
            Dispose();
            throw;
        }
    }

    /// <summary>Driver description for the adapter selected by the created hardware device.</summary>
    public string AdapterName { get; }

    /// <summary>Borrowed device for drawing on the creating thread only.</summary>
    public Device Device { get; }

    /// <summary>Returns false during a temporary loss. Callers must rebind all state after a reset.</summary>
    public bool Begin() {
        var result = Device.TestCooperativeLevel();
        if (result == ResultCode.DeviceLost) return false;
        if (result == ResultCode.DeviceNotReset) Device.Reset(Parameters);
        else result.CheckError();
        Device.BeginScene();
        return true;
    }

    /// <summary>Ends the scene and optionally submits it to the registered window.</summary>
    public void End(bool present) {
        Device.EndScene();
        if (present) Device.Present();
    }

    /// <summary>Creates a caller-owned managed texture from tightly packed RGBA8 texels.</summary>
    public Texture Upload(byte[] rgba, int width, int height) {
        if (width <= 0 || height <= 0 || rgba.Length != checked(width * height * 4))
            throw new ArgumentException("Expected four bytes per texel.");
        var texture = new Texture(Device, width, height, 1, Usage.None, Format.A8R8G8B8, Pool.Managed);
        try {
            Update(texture, rgba, 0, 0, width, height, width * 4);
            return texture;
        } catch {
            texture.Dispose();
            throw;
        }
    }

    /// <summary>Converts the requested rectangle to BGRA8 while respecting both scanline pitches.</summary>
    public static void Update(Texture texture, byte[] rgba, int x, int y, int width, int height, int stride) {
        var desc = texture.GetLevelDescription(0);
        if (x < 0 || y < 0 || width < 1 || height < 1 || x > desc.Width - width || y > desc.Height - height ||
            desc.Format != Format.A8R8G8B8 || stride < checked(width * 4) ||
            rgba.Length < checked(stride * (height - 1) + width * 4)) throw new ArgumentException("Invalid texture region.");
        var row = new byte[width * 4];
        var data = texture.LockRectangle(0, LockFlags.None);
        try {
            for (int i = 0; i < height; ++i) {
                Buffer.BlockCopy(rgba, i * stride, row, 0, row.Length);
                for (int j = 0; j < row.Length; j += 4) {
                    byte red = row[j];
                    row[j] = row[j + 2];
                    row[j + 2] = red;
                }
                System.Runtime.InteropServices.Marshal.Copy(row, 0, data.DataPointer + (i + y) * data.Pitch + x * 4, row.Length);
            }
        } finally {
            texture.UnlockRectangle(0);
        }
    }

    /// <summary>Swizzles RGBA to BGRA in place on the destination, including unaligned pitches and short rows.</summary>
    static void CopyBgra(ReadOnlySpan<byte> source, Span<byte> destination) {
        int i = 0;
        if (Vector128.IsHardwareAccelerated) {
            var order = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            for (; i <= source.Length - 16; i += 16) {
                var pixels = Vector128.Create(source.Slice(i, 16));
                Vector128.Shuffle(pixels, order).CopyTo(destination[i..]);
            }
        }
        for (; i < source.Length; i += 4) {
            destination[i] = source[i + 2];
            destination[i + 1] = source[i + 1];
            destination[i + 2] = source[i];
            destination[i + 3] = source[i + 3];
        }
    }

    /// <summary>Releases the device before its parent factory.</summary>
    public void Dispose() {
        Device?.Dispose();
        Factory.Dispose();
    }
}
