using System;
using System.Diagnostics;
using UnityEngine;

public class ForceBackgroundPerformance : MonoBehaviour
{
    void Start()
    {
        Application.runInBackground = true;
        try
        {
            // 提升进程优先级至最高（实时优先级可能影响系统稳定性，建议用High）
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;
            // 提升主线程优先级
            System.Threading.Thread.CurrentThread.Priority = System.Threading.ThreadPriority.Highest;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("需管理员权限提升优先级：" + e.Message);
        }
    }
}