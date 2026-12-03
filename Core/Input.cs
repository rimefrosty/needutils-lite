using RimeToolsNext.Native;

namespace RimeToolsNext.Core;

internal static class InputSender
{
    const uint KeyEventScanCode = 0x0008;
    const uint KeyEventKeyUp = 0x0002;
    const uint KeyEventExtended = 0x0001;
    const uint MouseLeftDown = 0x0002;
    const uint MouseLeftUp = 0x0004;

    /// <summary>Press and release a key using the profile's input mode.</summary>
    public static void TapKey(IntPtr window, Keys key, InputMode mode)
    {
        if (key == Keys.None) return;
        if (mode == InputMode.SendInput)
        {
            SendKey(key, up: false);
            SendKey(key, up: true);
        }
        else
        {
            TapKeyMessage(window, key);
        }
    }

    /// <summary>
    /// Always uses window messages. Safe to use while the physical key is held, because posted messages
    /// do not alter the system key state that GetAsyncKeyState reports.
    /// </summary>
    public static void TapKeyMessage(IntPtr window, Keys key, bool downOnly = false, bool upOnly = false)
    {
        if (key == Keys.None || window == IntPtr.Zero) return;
        var vk = (uint)key;
        var scan = NativeMethods.MapVirtualKey(vk, 0);
        var down = 1L | ((long)scan << 16) | (IsExtended(key) ? 1L << 24 : 0);
        var up = down | (1L << 30) | (1L << 31);
        if (!upOnly) NativeMethods.PostMessage(window, NativeMethods.WmKeyDown, (IntPtr)vk, (IntPtr)down);
        if (!downOnly) NativeMethods.PostMessage(window, NativeMethods.WmKeyUp, (IntPtr)vk, (IntPtr)up);
    }

    /// <summary>Presses and releases a key while a modifier is held down, so Shift+1 style shortcuts work.</summary>
    public static void TapKeyWithModifier(IntPtr window, Keys key, ModifierKey modifier, InputMode mode)
    {
        if (key == Keys.None) return;

        var mod = ModifierToKey(modifier);
        if (mod == Keys.None)
        {
            TapKey(window, key, mode);
            return;
        }

        if (mode == InputMode.SendInput)
        {
            SendKey(mod, up: false);
            SendKey(key, up: false);
            SendKey(key, up: true);
            SendKey(mod, up: true);
            return;
        }

        TapKeyMessage(window, mod, downOnly: true);
        TapKeyMessage(window, key);
        TapKeyMessage(window, mod, upOnly: true);
    }

    static Keys ModifierToKey(ModifierKey modifier) => modifier switch
    {
        ModifierKey.Shift => Keys.ShiftKey,
        ModifierKey.Control => Keys.ControlKey,
        ModifierKey.Alt => Keys.Menu,
        _ => Keys.None,
    };

    /// <summary>
    /// Presses the left button at the current cursor position. Game clients poll the mouse instead of reading button
    /// messages, so the click must be real and the button must stay down long enough to be sampled: pair this with
    /// <see cref="MouseUp"/> a few dozen milliseconds later. Returns false when nothing was sent (window not under the
    /// cursor, or Windows refused the injection).
    /// </summary>
    public static bool MouseDown(IntPtr window)
    {
        if (window == IntPtr.Zero || !NativeMethods.IsCursorOverWindow(window)) return false;
        return SendMouse(MouseLeftDown);
    }

    /// <summary>Releases the left button, completing a click started with <see cref="MouseDown"/>.</summary>
    public static void MouseUp() => SendMouse(MouseLeftUp);

    /// <summary>
    /// Fallback for windows that read their own message queue: posts the button messages instead of injecting them.
    /// Clients that poll the mouse (which is why this fallback exists) ignore these.
    /// </summary>
    public static void PostClick(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        var point = Cursor.Position;
        if (!NativeMethods.ScreenToClient(window, ref point)) return;
        var lParam = ((long)point.Y << 16) | ((long)point.X & 0xFFFF);
        NativeMethods.PostMessage(window, NativeMethods.WmMouseMove, IntPtr.Zero, (IntPtr)lParam);
        NativeMethods.PostMessage(window, NativeMethods.WmLButtonDown, (IntPtr)1, (IntPtr)lParam);
        NativeMethods.PostMessage(window, NativeMethods.WmLButtonUp, IntPtr.Zero, (IntPtr)lParam);
    }

    static void SendKey(Keys key, bool up)
    {
        var vk = (uint)key;
        var scan = NativeMethods.MapVirtualKey(vk, 0);
        var flags = (up ? KeyEventKeyUp : 0u) | (IsExtended(key) ? KeyEventExtended : 0u);
        if (scan != 0) flags |= KeyEventScanCode;

        var input = new Input
        {
            type = 1,
            u = new InputUnion { ki = new KeybdInput { wVk = scan != 0 ? (ushort)0 : (ushort)vk, wScan = (ushort)scan, dwFlags = flags } },
        };
        NativeMethods.SendInput(1, new[] { input }, System.Runtime.InteropServices.Marshal.SizeOf<Input>());
    }

    static bool SendMouse(uint flags)
    {
        var input = new Input { type = 0, u = new InputUnion { mi = new MouseInput { dwFlags = flags } } };
        return NativeMethods.SendInput(1, new[] { input }, System.Runtime.InteropServices.Marshal.SizeOf<Input>()) == 1;
    }

    static bool IsExtended(Keys key) => key is Keys.Insert or Keys.Delete or Keys.Home or Keys.End
        or Keys.PageUp or Keys.PageDown or Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.NumLock;
}

internal static class KeyNames
{
    public static readonly Keys[] Choices = BuildChoices();

    static Keys[] BuildChoices()
    {
        var list = new List<Keys> { Keys.None };
        for (var k = Keys.F1; k <= Keys.F12; k++) list.Add(k);
        for (var k = Keys.D0; k <= Keys.D9; k++) list.Add(k);
        for (var k = Keys.A; k <= Keys.Z; k++) list.Add(k);
        list.AddRange(new[] { Keys.Insert, Keys.Delete, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Space });
        list.AddRange(new[]
        {
            Keys.Oemcomma, Keys.OemPeriod, Keys.OemQuestion, Keys.OemSemicolon, Keys.OemQuotes,
            Keys.OemOpenBrackets, Keys.OemCloseBrackets, Keys.OemMinus, Keys.Oemplus,
        });
        return list.ToArray();
    }

    public static string Display(Keys key)
    {
        if (key == Keys.None) return "(none)";
        if (key >= Keys.D0 && key <= Keys.D9) return ((char)('0' + (key - Keys.D0))).ToString();
        return key switch
        {
            Keys.Oemcomma => ",",
            Keys.OemPeriod => ".",
            Keys.OemQuestion => "/",
            Keys.OemSemicolon => ";",
            Keys.OemQuotes => "'",
            Keys.OemOpenBrackets => "[",
            Keys.OemCloseBrackets => "]",
            Keys.OemMinus => "-",
            Keys.Oemplus => "=",
            _ => key.ToString(),
        };
    }
}
