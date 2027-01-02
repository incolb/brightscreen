using System.Runtime.InteropServices;
using System.Windows.Interop;
using BrightScreen.Core.Services;

namespace BrightScreen.Services;

public enum HotkeyAction
{
    BrightnessUp = 101,
    BrightnessDown = 102,
    ContrastUp = 103,
    ContrastDown = 104,
    ToggleNightMode = 105,
    EmergencyReset = 106,
    ToggleFlyout = 107
}

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_NOREPEAT = 0x4000;

    private const uint VK_LEFT = 0x25;
    private const uint VK_UP = 0x26;
    private const uint VK_RIGHT = 0x27;
    private const uint VK_DOWN = 0x28;
    private const uint VK_B = 0x42;
    private const uint VK_N = 0x4E;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _hwndSource;
    private readonly HashSet<int> _registeredIds = new();
    private bool _enabled;
    private uint _resetModifiers = HotkeyFormatting.DefaultResetModifiers;
    private uint _resetVirtualKey = HotkeyFormatting.DefaultResetVirtualKey;

    public event Action<HotkeyAction>? HotkeyPressed;

    public void Initialize(bool enable, uint resetModifiers, uint resetVirtualKey)
    {
        if (HotkeyFormatting.IsValidBinding(resetModifiers, resetVirtualKey))
        {
            _resetModifiers = resetModifiers;
            _resetVirtualKey = resetVirtualKey;
        }

        if (_hwndSource is null)
        {
            var parameters = new HwndSourceParameters("BrightScreenHotkeySink")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0
            };
            _hwndSource = new HwndSource(parameters);
            _hwndSource.AddHook(WndProc);
        }

        SetEnabled(enable);
    }

    public void SetEnabled(bool enabled)
    {
        if (_hwndSource is null) return;
        if (_enabled == enabled && (enabled ? _registeredIds.Count > 0 : _registeredIds.Count == 0))
        {
            return;
        }

        UnregisterAll();
        _enabled = enabled;
        if (!enabled) return;

        IntPtr handle = _hwndSource.Handle;
        uint ctrlAlt = MOD_CONTROL | MOD_ALT;

        TryRegister(handle, HotkeyAction.BrightnessUp, ctrlAlt, VK_UP);
        TryRegister(handle, HotkeyAction.BrightnessDown, ctrlAlt, VK_DOWN);
        TryRegister(handle, HotkeyAction.ContrastUp, ctrlAlt, VK_RIGHT);
        TryRegister(handle, HotkeyAction.ContrastDown, ctrlAlt, VK_LEFT);
        TryRegister(handle, HotkeyAction.ToggleNightMode, ctrlAlt | MOD_NOREPEAT, VK_N);
        TryRegister(handle, HotkeyAction.EmergencyReset, _resetModifiers | MOD_NOREPEAT, _resetVirtualKey);
        TryRegister(handle, HotkeyAction.ToggleFlyout, ctrlAlt | MOD_NOREPEAT, VK_B);
    }

    public bool UpdateResetHotkey(uint newModifiers, uint newVirtualKey)
    {
        if (!HotkeyFormatting.IsValidBinding(newModifiers, newVirtualKey))
        {
            return false;
        }

        uint oldMods = _resetModifiers;
        uint oldVk = _resetVirtualKey;

        if (!_enabled || _hwndSource is null)
        {
            _resetModifiers = newModifiers;
            _resetVirtualKey = newVirtualKey;
            return true;
        }

        int resetId = (int)HotkeyAction.EmergencyReset;
        if (_registeredIds.Remove(resetId))
        {
            try { UnregisterHotKey(_hwndSource.Handle, resetId); } catch { }
        }

        if (TryRegister(_hwndSource.Handle, HotkeyAction.EmergencyReset, newModifiers | MOD_NOREPEAT, newVirtualKey))
        {
            _resetModifiers = newModifiers;
            _resetVirtualKey = newVirtualKey;
            AppLogger.Info("Hotkeys", $"Updated backup reset hotkey to {HotkeyFormatting.Format(newModifiers, newVirtualKey)}");
            return true;
        }

        // Roll back to previous binding if Windows reports the shortcut is taken
        TryRegister(_hwndSource.Handle, HotkeyAction.EmergencyReset, oldMods | MOD_NOREPEAT, oldVk);
        return false;
    }

    private bool TryRegister(IntPtr handle, HotkeyAction action, uint modifiers, uint vk)
    {
        int id = (int)action;
        if (RegisterHotKey(handle, id, modifiers, vk))
        {
            _registeredIds.Add(id);
            return true;
        }
        return false;
    }

    private void UnregisterAll()
    {
        if (_hwndSource is null) return;
        foreach (int id in _registeredIds)
        {
            try { UnregisterHotKey(_hwndSource.Handle, id); } catch { }
        }
        _registeredIds.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (Enum.IsDefined(typeof(HotkeyAction), id))
            {
                HotkeyPressed?.Invoke((HotkeyAction)id);
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
    }
}
