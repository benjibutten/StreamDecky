using System.Runtime.InteropServices;
using StreamDecky.Services;

namespace StreamDecky.Helpers;

/// <summary>
/// Simulates keyboard input using the Win32 SendInput API.
/// Unlike SendKeys, this works with games (DirectInput/Raw Input).
/// </summary>
public static class InputSimulator
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScan(char ch);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ToUnicode(uint virtualKey, uint scanCode, byte[] keyState, [Out] char[] buffer, int bufferLength, uint flags);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_SCANCODE = 0x0008;
    private const uint KEYEVENTF_UNICODE = 0x0004;
    private const uint MAPVK_VK_TO_VSC = 0;

    private const ushort VK_SHIFT = 0x10;
    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_MENU = 0x12; // Alt
    private const ushort VK_LWIN = 0x5B;
    private const ushort VK_RWIN = 0x5C;

    #region Structs

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public INPUTUNION u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    #endregion

    private static readonly Dictionary<string, ushort> SpecialKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ENTER"] = 0x0D, ["RETURN"] = 0x0D,
        ["TAB"] = 0x09,
        ["ESC"] = 0x1B, ["ESCAPE"] = 0x1B,
        ["BS"] = 0x08, ["BKSP"] = 0x08, ["BACKSPACE"] = 0x08,
        ["DEL"] = 0x2E, ["DELETE"] = 0x2E,
        ["INS"] = 0x2D, ["INSERT"] = 0x2D,
        ["HOME"] = 0x24,
        ["END"] = 0x23,
        ["PGUP"] = 0x21,
        ["PGDN"] = 0x22,
        ["UP"] = 0x26,
        ["DOWN"] = 0x28,
        ["LEFT"] = 0x25,
        ["RIGHT"] = 0x27,
        ["F1"] = 0x70, ["F2"] = 0x71, ["F3"] = 0x72, ["F4"] = 0x73,
        ["F5"] = 0x74, ["F6"] = 0x75, ["F7"] = 0x76, ["F8"] = 0x77,
        ["F9"] = 0x78, ["F10"] = 0x79, ["F11"] = 0x7A, ["F12"] = 0x7B,
        ["CAPSLOCK"] = 0x14,
        ["NUMLOCK"] = 0x90,
        ["SCROLLLOCK"] = 0x91,
        ["PRTSC"] = 0x2C,
        ["BREAK"] = 0x13, ["PAUSE"] = 0x13,
        [" "] = 0x20,
    };

    /// <summary>
    /// Send key presses via SendInput, parsing SendKeys format.
    /// Supports: ^=Ctrl, +=Shift, %=Alt, {KEY} for special keys.
    /// Uses scan-code-only mode for game compatibility.
    /// Sends key down/up separately with delays so games register the press.
    /// </summary>
    public static async Task SendKeyPressAsync(string sendKeysFormat)
    {
        if (string.IsNullOrEmpty(sendKeysFormat)) return;

        int i = 0;
        bool ctrlDown = false, shiftDown = false, altDown = false;

        while (i < sendKeysFormat.Length)
        {
            char c = sendKeysFormat[i];

            if (c == '^') { ctrlDown = true; i++; continue; }
            if (c == '+') { shiftDown = true; i++; continue; }
            if (c == '%') { altDown = true; i++; continue; }
            if (c == '~')
            {
                SendModifiersDown(ctrlDown, shiftDown, altDown);
                await PressKeyAsync(0x0D);
                SendModifiersUp(ref ctrlDown, ref shiftDown, ref altDown);
                i++;
                continue;
            }

            // Press modifiers before the key
            SendModifiersDown(ctrlDown, shiftDown, altDown);

            if (c == '{')
            {
                int end = sendKeysFormat.IndexOf('}', i + 1);
                if (end > i)
                {
                    string keyName = sendKeysFormat.Substring(i + 1, end - i - 1);

                    // Check for repeat syntax like {KEY N}
                    int spaceIdx = keyName.LastIndexOf(' ');
                    int repeatCount = 1;
                    string actualKeyName = keyName;
                    if (spaceIdx > 0 && int.TryParse(keyName.Substring(spaceIdx + 1), out int count))
                    {
                        actualKeyName = keyName.Substring(0, spaceIdx);
                        repeatCount = Math.Max(1, count);
                    }

                    if (SpecialKeys.TryGetValue(actualKeyName, out ushort vk))
                    {
                        for (int r = 0; r < repeatCount; r++)
                            await PressKeyAsync(vk);
                    }
                    else if (actualKeyName.Length == 1)
                    {
                        for (int r = 0; r < repeatCount; r++)
                            await PressCharAsync(actualKeyName[0], FindKey(actualKeyName[0]));
                    }
                    i = end + 1;
                }
                else
                {
                    i++;
                }
            }
            else if (c == '(' || c == ')')
            {
                if (c == ')')
                    SendModifiersUp(ref ctrlDown, ref shiftDown, ref altDown);
                i++;
                continue;
            }
            else
            {
                await PressCharAsync(c, FindKey(c));
                i++;
            }

            SendModifiersUp(ref ctrlDown, ref shiftDown, ref altDown);
        }

        // Release any remaining modifiers
        if (ctrlDown) SendScanCodeUp(VK_CONTROL);
        if (shiftDown) SendScanCodeUp(VK_SHIFT);
        if (altDown) SendScanCodeUp(VK_MENU);
    }

    /// <summary>
    /// Type text character-by-character using scan-code key events for better game compatibility.
    /// Each line break is one press of Enter. Throws <see cref="InputTargetLostException"/>
    /// before the first character that <paramref name="target"/> would not receive, and pauses
    /// while the overlay is open or the user holds Ctrl, Alt or the Windows key.
    /// </summary>
    public static async Task SendTextAsync(string text, InputTarget target, int keyHoldMs = 12, int interKeyDelayMs = 6, bool useNaturalCadence = false)
    {
        if (string.IsNullOrEmpty(text)) return;

        int burstRemaining = useNaturalCadence ? Random.Shared.Next(3, 8) : int.MaxValue;

        foreach (char c in text.ReplaceLineEndings("\n"))
        {
            await target.EnsureFocusedAsync();
            // The user's own Ctrl, for example from the overlay hotkey, would turn the letter into a shortcut.
            while (IsShortcutModifierHeld())
            {
                await Task.Delay(10);
                await target.EnsureFocusedAsync();
            }

            int holdMs = useNaturalCadence ? Random.Shared.Next(8, 20) : keyHoldMs;
            await PressCharAsync(c, FindTextKey(c), holdMs);

            int delayMs;
            if (useNaturalCadence)
            {
                bool isPausePunctuation = c is ' ' or '.' or ',' or '!' or '?' or ':' or ';' or '\n';

                if (isPausePunctuation)
                {
                    delayMs = Random.Shared.Next(70, 180);
                    burstRemaining = Random.Shared.Next(3, 8);
                }
                else
                {
                    delayMs = Random.Shared.Next(10, 30);
                    burstRemaining--;

                    if (burstRemaining <= 0)
                    {
                        delayMs += Random.Shared.Next(55, 170);
                        burstRemaining = Random.Shared.Next(3, 9);
                    }
                    else if (Random.Shared.NextDouble() < 0.06)
                    {
                        delayMs += Random.Shared.Next(35, 110);
                    }
                }
            }
            else
            {
                delayMs = interKeyDelayMs;
            }

            if (delayMs > 0)
                await Task.Delay(delayMs);
        }
    }

    private static bool IsShortcutModifierHeld() =>
        RawInputInterop.IsKeyPressed(VK_CONTROL)
        || RawInputInterop.IsKeyPressed(VK_MENU)
        || RawInputInterop.IsKeyPressed(VK_LWIN)
        || RawInputInterop.IsKeyPressed(VK_RWIN);

    /// <summary>
    /// Send Enter key via SendInput (scan code mode).
    /// </summary>
    public static async Task SendEnterAsync()
    {
        await PressKeyAsync(0x0D);
    }

    /// <summary>
    /// Send Ctrl+V (paste) via SendInput (scan code mode).
    /// </summary>
    public static Task SendPasteAsync() => SendCtrlChordAsync(0x56 /* V */);

    /// <summary>
    /// Send Ctrl+C (copy) via SendInput (scan code mode).
    /// </summary>
    public static Task SendCopyAsync() => SendCtrlChordAsync(0x43 /* C */);

    private static async Task SendCtrlChordAsync(ushort vk)
    {
        // Injected modifier state outlives the process, so an exception between
        // down and up would leave the user's Ctrl key stuck.
        SendScanCodeDown(VK_CONTROL);
        try
        {
            await Task.Delay(30);
            await PressKeyAsync(vk);
        }
        finally
        {
            SendScanCodeUp(VK_CONTROL);
        }
    }

    /// <summary>
    /// Press a key down, hold for a short duration, then release.
    /// Games need time between down and up to register the press.
    /// </summary>
    private static async Task PressKeyAsync(ushort vk, int holdMs = 50)
    {
        SendScanCodeDown(vk);
        await Task.Delay(holdMs);
        SendScanCodeUp(vk);
    }

    /// <summary>
    /// Presses <paramref name="foundKey"/> with its modifiers, or sends <paramref name="c"/> as a
    /// Unicode character when it is null.
    /// </summary>
    private static async Task PressCharAsync(char c, (ushort Vk, bool Shift, bool Ctrl, bool Alt)? foundKey, int holdMs = 50)
    {
        if (c == '\r' || c == '\n')
        {
            await PressKeyAsync(0x0D, holdMs);
            return;
        }

        if (c == '\t')
        {
            await PressKeyAsync(0x09, holdMs);
            return;
        }

        if (foundKey is not { } key)
        {
            var down = new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new INPUTUNION { ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE } }
            };
            var up = new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new INPUTUNION { ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP } }
            };
            SendInput(1, [down], Marshal.SizeOf<INPUT>());
            await Task.Delay(Math.Max(1, holdMs));
            SendInput(1, [up], Marshal.SizeOf<INPUT>());
            return;
        }

        if (key.Ctrl) SendScanCodeDown(VK_CONTROL);
        if (key.Alt) SendScanCodeDown(VK_MENU);
        if (key.Shift) SendScanCodeDown(VK_SHIFT);

        try
        {
            await PressKeyAsync(key.Vk, holdMs);
        }
        finally
        {
            if (key.Shift) SendScanCodeUp(VK_SHIFT);
            if (key.Alt) SendScanCodeUp(VK_MENU);
            if (key.Ctrl) SendScanCodeUp(VK_CONTROL);
        }
    }

    /// <summary>
    /// Finds the key and modifiers that type <paramref name="c"/> on the current keyboard
    /// layout, or null when no single key press does.
    /// </summary>
    internal static (ushort Vk, bool Shift, bool Ctrl, bool Alt)? FindKey(char c)
    {
        short result = VkKeyScan(c);
        if (result == -1)
            return null;

        return ((ushort)(result & 0xFF), (result & 0x100) != 0, (result & 0x200) != 0, (result & 0x400) != 0);
    }

    /// <summary>
    /// Like <see cref="FindKey"/>, but null for a dead key too. Those, such as ´ and ~ on a
    /// Swedish keyboard, type nothing until the next key and then merge with it.
    /// </summary>
    internal static (ushort Vk, bool Shift, bool Ctrl, bool Alt)? FindTextKey(char c) =>
        FindKey(c) is { } key && !IsDeadKey(key.Vk, key.Shift, key.Ctrl, key.Alt) ? key : null;

    private static bool IsDeadKey(ushort vk, bool shift, bool ctrl, bool alt)
    {
        const byte pressed = 0x80;
        const uint leaveKeyboardStateAlone = 0x4;

        var keyState = new byte[256];
        if (shift) keyState[VK_SHIFT] = pressed;
        if (ctrl) keyState[VK_CONTROL] = pressed;
        if (alt) keyState[VK_MENU] = pressed;

        var buffer = new char[8];
        return ToUnicode(vk, MapVirtualKey(vk, MAPVK_VK_TO_VSC), keyState, buffer, buffer.Length, leaveKeyboardStateAlone) < 0;
    }

    private static void SendModifiersDown(bool ctrl, bool shift, bool alt)
    {
        if (ctrl) SendScanCodeDown(VK_CONTROL);
        if (shift) SendScanCodeDown(VK_SHIFT);
        if (alt) SendScanCodeDown(VK_MENU);
    }

    private static void SendModifiersUp(ref bool ctrl, ref bool shift, ref bool alt)
    {
        if (alt) { SendScanCodeUp(VK_MENU); alt = false; }
        if (shift) { SendScanCodeUp(VK_SHIFT); shift = false; }
        if (ctrl) { SendScanCodeUp(VK_CONTROL); ctrl = false; }
    }

    /// <summary>
    /// Send a single scan code key-down event.
    /// Uses KEYEVENTF_SCANCODE so games (DirectInput/Raw Input) see it.
    /// </summary>
    private static void SendScanCodeDown(ushort vk)
    {
        SendInput(1, [BuildKeyInput(vk, keyUp: false)], Marshal.SizeOf<INPUT>());
    }

    /// <summary>
    /// Send a single scan code key-up event.
    /// </summary>
    private static void SendScanCodeUp(ushort vk)
    {
        SendInput(1, [BuildKeyInput(vk, keyUp: true)], Marshal.SizeOf<INPUT>());
    }

    private static INPUT BuildKeyInput(ushort vk, bool keyUp)
    {
        uint flags = keyUp ? KEYEVENTF_KEYUP : 0;
        ushort scan = (ushort)(MapVirtualKey(vk, MAPVK_VK_TO_VSC) & 0xFF);

        // Pause has no single-byte scan code (its make code is the E1-prefixed
        // sequence E1 1D 45), so MapVirtualKey returns 0 and a scan-code event
        // would send nothing. Fall back to the virtual key for such keys.
        if (scan == 0)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = flags } }
            };
        }

        return new INPUT
        {
            type = INPUT_KEYBOARD,
            u = new INPUTUNION
            {
                ki = new KEYBDINPUT
                {
                    wVk = 0,
                    wScan = scan,
                    dwFlags = flags | KEYEVENTF_SCANCODE | (IsExtendedKey(vk) ? KEYEVENTF_EXTENDEDKEY : 0),
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };
    }

    private static bool IsExtendedKey(ushort vk) => vk is
        0x21 or 0x22 or 0x23 or 0x24 // Page Up/Down, End, Home
        or 0x25 or 0x26 or 0x27 or 0x28 // Arrow keys
        or 0x2D or 0x2E // Insert, Delete
        or 0x6F // Numpad Divide
        or 0x90 // Num Lock needs the extended flag to distinguish it from Pause
        or 0xA3 or 0xA5; // Right Ctrl, Right Alt
}
