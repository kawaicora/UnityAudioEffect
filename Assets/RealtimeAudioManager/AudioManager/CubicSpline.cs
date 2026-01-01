using System;

namespace AudioManager
{
    /// <summary>
    /// 三次样条插值类 (Cubic Spline Interpolation)。
    /// 用于在给定的一组数据点之间进行平滑插值。
    /// </summary>
    public class CubicSpline
    {
        private readonly float[] a;
        private readonly float[] b;
        private readonly float[] c;
        private readonly float[] d;
        private readonly float[] x;

        /// <summary>
        /// 初始化 CubicSpline 类的新实例。
        /// </summary>
        /// <param name="x">已知数据点的 x 坐标数组（必须递增排序）。</param>
        /// <param name="y">已知数据点的 y 坐标数组。</param>
        public CubicSpline(float[] x, float[] y)
        {
            int n = x.Length;
            this.x = x;
            a = new float[n];
            b = new float[n];
            c = new float[n];
            d = new float[n];

            float[] h = new float[n - 1];
            float[] alpha = new float[n - 1];
            for (int i = 0; i < n - 1; i++)
            {
                h[i] = x[i + 1] - x[i];
                if (i > 0)
                {
                    alpha[i] = (3 / h[i]) * (y[i + 1] - y[i]) - (3 / h[i - 1]) * (y[i] - y[i - 1]);
                }
            }

            float[] l = new float[n];
            float[] mu = new float[n];
            float[] z = new float[n];
            l[0] = 1;
            mu[0] = 0;
            z[0] = 0;
            for (int i = 1; i < n - 1; i++)
            {
                l[i] = 2 * (x[i + 1] - x[i - 1]) - h[i - 1] * mu[i - 1];
                mu[i] = h[i] / l[i];
                z[i] = (alpha[i] - h[i - 1] * z[i - 1]) / l[i];
            }
            l[n - 1] = 1;
            z[n - 1] = 0;
            c[n - 1] = 0;

            for (int j = n - 2; j >= 0; j--)
            {
                c[j] = z[j] - mu[j] * c[j + 1];
                b[j] = (y[j + 1] - y[j]) / h[j] - h[j] * (c[j + 1] + 2 * c[j]) / 3;
                d[j] = (c[j + 1] - c[j]) / (3 * h[j]);
                a[j] = y[j];
            }
        }

        /// <summary>
        /// 计算指定 x 值处的插值结果。
        /// </summary>
        /// <param name="xVal">要插值的 x 坐标。</param>
        /// <returns>插值得到的 y 值。</returns>
        public float Interpolate(float xVal)
        {
            int i = Array.BinarySearch(x, xVal);
            if (i < 0)
            {
                i = ~i - 1;
            }
            float dx = xVal - x[i];
            return a[i] + b[i] * dx + c[i] * dx * dx + d[i] * dx * dx * dx;
        }
    }
}
