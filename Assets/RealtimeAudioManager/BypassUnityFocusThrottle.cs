using System;
using System.Runtime.InteropServices;
using UnityEngine;

public class BypassUnityFocusThrottle : MonoBehaviour
{
    [DllImport("user32.dll")]
    private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    // Windows消息：模拟窗口激活
    private const uint WM_ACTIVATE = 0x0006;
    private const uint WA_ACTIVE = 1;

    private IntPtr unityWindowHandle;

    void Start()
    {
        Application.runInBackground = true;
        // 获取Unity窗口句柄（窗口标题可在Player Settings中设置）
        unityWindowHandle = FindWindow(null, "你的窗口标题"); // 替换为你的程序窗口标题
    }

    void Update()
    {
        if (unityWindowHandle != IntPtr.Zero)
        {
            // 每帧向Unity窗口发送“激活”消息，欺骗引擎认为窗口始终在前台
            PostMessage(unityWindowHandle, WM_ACTIVATE, (IntPtr)WA_ACTIVE, IntPtr.Zero);
        }
    }
}