using System;
using NAudio.CoreAudioApi;

namespace CardDesk;

public static class CoreAudioService
{
    private static MMDeviceEnumerator? _enumerator;
    private static MMDevice? _device;

    private static MMDevice? Device()
    {
        try
        {
            _enumerator ??= new MMDeviceEnumerator();
            _device ??= _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return _device;
        }
        catch
        {
            return null;
        }
    }

    public static float GetVolume()
    {
        try
        {
            return Device()?.AudioEndpointVolume.MasterVolumeLevelScalar ?? 0f;
        }
        catch
        {
            return 0f;
        }
    }

    public static bool IsMuted()
    {
        try
        {
            return Device()?.AudioEndpointVolume.Mute ?? false;
        }
        catch
        {
            return false;
        }
    }

    public static void SetVolume(float scalar)
    {
        try
        {
            var device = Device();
            if (device is not null)
            {
                device.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(scalar, 0f, 1f);
            }
        }
        catch
        {
            // Ignore audio endpoint errors; the UI remains usable.
        }
    }

    public static void ToggleMute()
    {
        try
        {
            var device = Device();
            if (device is not null)
            {
                device.AudioEndpointVolume.Mute = !device.AudioEndpointVolume.Mute;
            }
        }
        catch
        {
            // Ignore audio endpoint errors.
        }
    }
}
