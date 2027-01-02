using BrightScreen.Core.Math;
using BrightScreen.Core.Services;

namespace BrightScreen.Core.Native;

/// <summary>
/// Wraps Windows Magnification API (MagSetFullscreenColorEffect) to provide real-time,
/// zero-CPU DWM 5x5 color matrix effects (Saturation, Grayscale, Sepia, Invert, and
/// guaranteed DWM fallback when GDI gamma is blocked or Windows HDR is active).
/// Gracefully degrades on stripped Windows builds where Magnification.dll is unavailable.
/// </summary>
public sealed class MagnificationBackend : IDisposable
{
    private readonly object _lock = new();
    private bool _initialized;
    private bool _effectActive;
    private bool _failedPermanently;

    public bool ApplyMatrix(float[] matrix)
    {
        if (matrix.Length != 25 || _failedPermanently) return false;

        lock (_lock)
        {
            bool isIdentity = ColorMatrixCalculator.IsIdentity(matrix);
            if (isIdentity && !_effectActive)
            {
                return true;
            }

            try
            {
                if (!_initialized)
                {
                    if (!Win32DisplayApi.MagInitialize())
                    {
                        _failedPermanently = true;
                        AppLogger.Warn("Magnification", "MagInitialize returned false; disabling DWM matrix backend.");
                        return false;
                    }
                    _initialized = true;
                }

                var effect = new Win32DisplayApi.MAGCOLOREFFECT { transform = matrix };
                bool ok = Win32DisplayApi.MagSetFullscreenColorEffect(ref effect);
                if (ok)
                {
                    _effectActive = !isIdentity;
                }
                return ok;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                _failedPermanently = true;
                AppLogger.Warn("Magnification", $"Magnification.dll unavailable on this Windows build: {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Magnification", "Unexpected error applying color matrix", ex);
                return false;
            }
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            if (!_initialized) return;

            if (_effectActive)
            {
                try
                {
                    var identity = new Win32DisplayApi.MAGCOLOREFFECT
                    {
                        transform = ColorMatrixCalculator.CreateIdentity()
                    };
                    Win32DisplayApi.MagSetFullscreenColorEffect(ref identity);
                }
                catch { }
                _effectActive = false;
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            Reset();
            if (_initialized)
            {
                try
                {
                    Win32DisplayApi.MagUninitialize();
                }
                catch { }
                _initialized = false;
            }
        }
    }
}
