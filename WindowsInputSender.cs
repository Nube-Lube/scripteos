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
    private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    // Mouse messages
    private const uint WM_MOUSEMOVE = 0x0200;
    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_RBUTTONDOWN = 0x0204;
    private const uint WM_RBUTTONUP = 0x0205;

    private IntPtr targetHwnd;
    private IntPtr childHwnd;

    [Header("Target Window")]
    [SerializeField] private string windowTitle = "BlueStacks App Player";
    [SerializeField] private string childWindowTitle = "HD-Player";

    void Start()
    {
        StartCoroutine(InitializeWindow());
    }

    private IEnumerator InitializeWindow()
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

        int steps = Mathf.Max(5, Mathf.RoundToInt(duration / 0.02f)); // ~100fps movement
        for (int i = 0; i <= steps; i++)
        {
            yield return new WaitForSecondsRealtime(0.02f); // 10ms per step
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
        PostMessage(childHwnd, 0x0100, (IntPtr)KeyCodeToVK(key), IntPtr.Zero); // WM_KEYDOWN
    }

    public void SendKeyUp(KeyCode key)
    {
        if (childHwnd == IntPtr.Zero) return;
        PostMessage(childHwnd, 0x0101, (IntPtr)KeyCodeToVK(key), IntPtr.Zero); // WM_KEYUP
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
            default: return (int)key;
        }
    }
}
