using System.Runtime.InteropServices;
using UnityEngine;

public class DisableBackgroundThrottle : MonoBehaviour
{
    // 修正64位系统下的API调用声明
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState([In] uint esFlags);

    // 阻止系统对当前线程进行性能节流的标志位
    private const uint ES_CONTINUOUS = 0x80000000;
    private const uint ES_SYSTEM_REQUIRED = 0x00000001;
    private const uint ES_DISPLAY_REQUIRED = 0x00000002;

    void Start()
    {
        Application.runInBackground = true;
        
        try
        {
            // 强制线程保持活跃状态，不进入低功耗模式
            // 同时保持显示器不关闭
            SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("设置线程执行状态失败: " + e.Message);
        }
    }

    void OnDestroy()
    {
        try
        {
            // 恢复默认设置
            SetThreadExecutionState(ES_CONTINUOUS);
        }
        catch
        {
            // 忽略退出时的错误
        }
    }
}
