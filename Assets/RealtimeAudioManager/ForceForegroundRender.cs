using System;
using System.Runtime.InteropServices;
using UnityEngine;

public class ForceForegroundRender : MonoBehaviour
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    
    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
    
    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    void Start()
    {
        Application.runInBackground = true;
        // 强制窗口保持"应用程序窗口"样式，绕过非激活降频
        IntPtr hWnd = GetActiveWindow();
        if (hWnd != IntPtr.Zero)
        {
            IntPtr exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE);
            exStyle = (IntPtr)((int)exStyle & ~WS_EX_TOOLWINDOW | WS_EX_APPWINDOW);
            SetWindowLongPtr(hWnd, GWL_EXSTYLE, exStyle);
        }
    }
}