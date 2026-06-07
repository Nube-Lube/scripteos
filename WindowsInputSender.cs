using System;
using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine;

[CLSCompliant(false)]
public class WindowInputSender : MonoBehaviour
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public KEYBDINPUT ki;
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

    // Mouse messages
    private const uint WM_MOUSEMOVE = 0x0200;
    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_RBUTTONDOWN = 0x0204;
    private const uint WM_RBUTTONUP = 0x0205;

    // Keyboard messages
    private const uint WM_KEYDOWN = 0x0100;
    private const uint WM_KEYUP = 0x0101;
    private const int SW_RESTORE = 9;
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_SCANCODE = 0x0008;
    private const uint MAPVK_VK_TO_VSC = 0;

    private IntPtr targetHwnd;
    private IntPtr childHwnd;
    private IntPtr unityHwnd;
    private bool isRefocusing = false;

    [Header("Target Window")]
    [SerializeField] private string windowTitle = "BlueStacks App Player";
    [SerializeField] private string childWindowTitle = "HD-Player";

    [Header("Keyboard Input")]
    [SerializeField] private bool useHardwareKeyboardInput = true;
    [SerializeField] private bool focusTargetBeforeKeyboardInput = true;


    public IEnumerator InitializeWindow()
    {
        int attempts = 0;
        while (targetHwnd == IntPtr.Zero && attempts < 10)
        {
            targetHwnd = FindWindow(null, windowTitle);
            attempts++;
            yield return new WaitForSeconds(0.5f);
        }

        if (targetHwnd == IntPtr.Zero)
        {
            Debug.LogError($"[WindowInputSender] Could not find window with title: {windowTitle}");
            yield break;
        }

        // Automatically find the HD Player child window
        childHwnd = FindChildWindowRecursive(targetHwnd, childWindowTitle);
        if (childHwnd == IntPtr.Zero)
        {
            Debug.LogError($"[WindowInputSender] Could not find child window: {childWindowTitle}");
        }
        else
        {
            Debug.Log("[WindowInputSender] Successfully hooked into child window.");
        }
    }

    private IntPtr FindChildWindowRecursive(IntPtr parent, string title)
    {
        IntPtr child = IntPtr.Zero;
        do
        {
            child = FindWindowEx(parent, child, null, null);
            if (child != IntPtr.Zero)
            {
                string childText = GetWindowText(child);
                if (childText == title)
                    return child;

                IntPtr result = FindChildWindowRecursive(child, title);
                if (result != IntPtr.Zero)
                    return result;
            }
        } while (child != IntPtr.Zero);
        return IntPtr.Zero;
    }

    // Optional: get window text using user32
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

    private string GetWindowText(IntPtr hwnd)
    {
        var sb = new System.Text.StringBuilder(256);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static IntPtr MakeLParam(int x, int y) => (IntPtr)((x & 0xFFFF) | (y << 16));

    private IntPtr ToClientLParam(int x, int y)
    {
        if (childHwnd == IntPtr.Zero) return IntPtr.Zero;
        POINT p = new POINT { X = x, Y = y };
        ScreenToClient(childHwnd, ref p);
        return MakeLParam(p.X, p.Y);
    }

    public void ForceFocus()
    {
        if (targetHwnd == IntPtr.Zero) return;

        if (IsIconic(targetHwnd))
            ShowWindow(targetHwnd, SW_RESTORE);

        SetForegroundWindow(targetHwnd);
    }

    /// Focus the Unity editor/player window by title.
    public void FocusUnity()
    {
        if (unityHwnd == IntPtr.Zero)
            unityHwnd = FindWindow(null, "Unity");

        if (unityHwnd == IntPtr.Zero)
            unityHwnd = FindWindow(null, "Unity Editor");

        if (unityHwnd != IntPtr.Zero)
        {
            if (IsIconic(unityHwnd))
                ShowWindow(unityHwnd, SW_RESTORE);
            SetForegroundWindow(unityHwnd);
        }
    }

    /// Full refocus cycle: release movement keys → focus Unity → focus BlueStacks → re-press movement keys.
    /// movementScript is passed in so we can read/write horizontal/vertical to restore state.
    public IEnumerator RefocusRoutine(movementScript moveScript)
    {
        if (isRefocusing) yield break;
        isRefocusing = true;

        // --- 1. Save and zero movement ---
        float savedH = 0f, savedV = 0f;
        if (moveScript != null)
        {
            savedH = moveScript.horizontal;
            savedV = moveScript.vertical;
            moveScript.horizontal = 0f;
            moveScript.vertical = 0f;
        }

        // Release all WASD keys so BlueStacks stops moving
        SendKeyUp(KeyCode.W);
        SendKeyUp(KeyCode.A);
        SendKeyUp(KeyCode.S);
        SendKeyUp(KeyCode.D);

        yield return new WaitForSecondsRealtime(0.05f);

        // --- 2. Focus Unity window ---
        FocusUnity();
        yield return new WaitForSecondsRealtime(0.1f);

        // --- 3. Focus BlueStacks window ---
        ForceFocus();
        yield return new WaitForSecondsRealtime(0.1f);

        // --- 4. Restore movement ---
        if (moveScript != null)
        {
            moveScript.horizontal = savedH;
            moveScript.vertical = savedV;
        }

        // Re-press keys that were held
        float threshold = 0.1f;
        if (savedV > threshold)  SendKeyDown(KeyCode.W);
        if (savedH < -threshold) SendKeyDown(KeyCode.A);
        if (savedV < -threshold) SendKeyDown(KeyCode.S);
        if (savedH > threshold)  SendKeyDown(KeyCode.D);

        isRefocusing = false;
    }

    private bool EnsureTargetFocused()
    {
        if (targetHwnd == IntPtr.Zero) return false;
        if (!focusTargetBeforeKeyboardInput) return true;
        if (isRefocusing) return false; // don't fight the refocus routine

        IntPtr foreground = GetForegroundWindow();
        if (foreground == targetHwnd || foreground == childHwnd)
            return true;

        // Not focused — skip hardware input, fall through to PostMessage
        return false;
    }

    private bool SendHardwareKey(int virtualKey, bool keyUp)
    {
        uint scanCode = MapVirtualKey((uint)virtualKey, MAPVK_VK_TO_VSC);
        INPUT input = new INPUT
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = scanCode == 0 ? (ushort)virtualKey : (ushort)0,
                    wScan = (ushort)scanCode,
                    dwFlags = (scanCode == 0 ? 0u : KEYEVENTF_SCANCODE) | (keyUp ? KEYEVENTF_KEYUP : 0u),
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };

        return SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT))) == 1;
    }

    private IntPtr MakeKeyLParam(int virtualKey, bool keyUp)
    {
        uint scanCode = MapVirtualKey((uint)virtualKey, MAPVK_VK_TO_VSC);
        int lParam = 1 | ((int)scanCode << 16);
        if (keyUp)
            lParam |= (1 << 30) | unchecked((int)0x80000000);
        return (IntPtr)lParam;
    }

    // ===== Mouse =====
    public void SendMouseMove(int x, int y)
    {
        if (childHwnd == IntPtr.Zero) return;
        PostMessage(childHwnd, WM_MOUSEMOVE, IntPtr.Zero, ToClientLParam(x, y));
    }

    public IEnumerator SendMouseDrag(int x0, int y0, int x1, int y1, float duration, float holdTime = 0f)
    {
        if (childHwnd == IntPtr.Zero) yield break;

        // Step 1: press down at start
        PostMessage(childHwnd, WM_LBUTTONDOWN, (IntPtr)1, ToClientLParam(x0, y0));

        int steps = Mathf.Max(5, Mathf.RoundToInt(duration / 0.01f)); // ~100fps movement
        for (int i = 0; i <= steps; i++)
        {
            yield return new WaitForSecondsRealtime(0.01f); // 10ms per step
            float t = i / (float)steps;
            int xi = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
            int yi = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));

            PostMessage(childHwnd, WM_MOUSEMOVE, (IntPtr)1, ToClientLParam(xi, yi));
        }

        // Step 2: hold in final position
        if (holdTime > 0f)
            yield return new WaitForSecondsRealtime(holdTime);

        // Step 3: release
        PostMessage(childHwnd, WM_LBUTTONUP, IntPtr.Zero, ToClientLParam(x1, y1));
    }

    public void SendLeftClick(int x, int y)
    {
        if (childHwnd == IntPtr.Zero) return;
        IntPtr lParam = ToClientLParam(x, y);
        PostMessage(childHwnd, WM_LBUTTONDOWN, (IntPtr)1, lParam);
        PostMessage(childHwnd, WM_LBUTTONUP, IntPtr.Zero, lParam);
    }

    public void SendRightClick(int x, int y)
    {
        if (childHwnd == IntPtr.Zero) return;
        IntPtr lParam = ToClientLParam(x, y);
        PostMessage(childHwnd, WM_RBUTTONDOWN, (IntPtr)2, lParam);
        PostMessage(childHwnd, WM_RBUTTONUP, IntPtr.Zero, lParam);
    }

    // ===== Keyboard =====
    public void SendKeyDown(KeyCode key)
    {
        if (childHwnd == IntPtr.Zero) return;

        int virtualKey = KeyCodeToVK(key);
        if (useHardwareKeyboardInput && EnsureTargetFocused())
        {
            if (SendHardwareKey(virtualKey, false))
                return;
        }

        PostMessage(childHwnd, WM_KEYDOWN, (IntPtr)virtualKey, MakeKeyLParam(virtualKey, false));
    }

    public void SendKeyUp(KeyCode key)
    {
        if (childHwnd == IntPtr.Zero) return;

        int virtualKey = KeyCodeToVK(key);
        if (useHardwareKeyboardInput && EnsureTargetFocused())
        {
            if (SendHardwareKey(virtualKey, true))
                return;
        }

        PostMessage(childHwnd, WM_KEYUP, (IntPtr)virtualKey, MakeKeyLParam(virtualKey, true));
    }

    public void SendKeyPress(KeyCode key, float delay = 0.05f)
    {
        StartCoroutine(KeyPressCoroutine(key, delay));
    }

    private IEnumerator KeyPressCoroutine(KeyCode key, float delay)
    {
        SendKeyDown(key);
        yield return new WaitForSecondsRealtime(delay);
        SendKeyUp(key);
    }

    private int KeyCodeToVK(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.W: return 0x57;
            case KeyCode.A: return 0x41;
            case KeyCode.S: return 0x53;
            case KeyCode.D: return 0x44;
            case KeyCode.Space: return 0x20;
            case KeyCode.Escape: return 0x1B;
            case KeyCode.LeftShift: return 0xA0;
            case KeyCode.RightShift: return 0xA1;
            case KeyCode.LeftControl: return 0xA2;
            case KeyCode.RightControl: return 0xA3;
            case KeyCode.LeftAlt: return 0xA4;
            case KeyCode.RightAlt: return 0xA5;
            case KeyCode.I: return 0x49;       // Added I
            case KeyCode.V: return 0x56;       // Added V
            case KeyCode.R: return 0x52;       // Added R
            case KeyCode.H: return 0x48;
            case KeyCode.BackQuote: return 0xC0;
            case KeyCode.Minus: return 0xBD;
            case KeyCode.Equals: return 0xBB;
            case KeyCode.LeftBracket: return 0xDB;
            case KeyCode.RightBracket: return 0xDD;
            case KeyCode.Backslash: return 0xDC;
            case KeyCode.Semicolon: return 0xBA;
            case KeyCode.Quote: return 0xDE;
            case KeyCode.Slash: return 0xBF;
            default: return (int)key;
        }
    }

}
