using System;
using System.Numerics;

namespace AudioManager
{
    /// <summary>
    /// 提供各种窗函数的类，用于信号处理。
    /// 可以减少频谱泄漏。
    /// </summary>
    public static class Window
    {
        /// <summary>
        /// 应用高斯窗 (Gaussian Window)。
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        public static void ApplyGaussianWindow(Complex[] data)
        {
            int N = data.Length;
            float sigma = N / 8.0f;  // 根据需要调整此值
            float mean = N / 2.0f;

            for (int i = 0; i < N; i++)
            {
                float window = (float)Math.Exp(-0.5 * Math.Pow((i - mean) / sigma, 2));
                data[i] *= window;
            }
        }

        /// <summary>
        /// 应用凯泽窗 (Kaiser Window)。
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        /// <param name="beta">Beta 参数，控制旁瓣衰减。默认 14.0。</param>
        public static void ApplyKaiserWindow(Complex[] data, float beta = 14.0f)
        {
            int N = data.Length;

            for (int i = 0; i < N; i++)
            {
                float window = I0(beta * (float)Math.Sqrt(1 - Math.Pow(2.0 * i / (N - 1) - 1, 2))) / I0(beta);
                data[i] *= window;
            }
        }

        /// <summary>
        /// 第一类修正贝塞尔函数 (I0)，用于凯泽窗计算。
        /// </summary>
        public static float I0(float x)
        {
            float sum = 1.0f;
            float term = 1.0f;
            int n = 1;

            while (term > 1e-15)
            {
                term *= x * x / (4.0f * n * n);
                sum += term;
                n++;
            }

            return sum;
        }

        /// <summary>
        /// 应用平顶窗 (Flattop Window)。
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        public static void ApplyFlattopWindow(Complex[] data)
        {
            int N = data.Length;

            // Flattop窗的系数
            float a0 = 1.0f;
            float a1 = 1.93f;
            float a2 = 1.29f;
            float a3 = 0.388f;
            float a4 = 0.032f;

            // 遍历每个样本，应用Flattop窗
            for (int i = 0; i < N; i++)
            {
                // Flattop窗的公式
                float window = a0 - a1 * (float)Math.Cos(2 * Math.PI * i / (N - 1))
                                + a2 * (float)Math.Cos(4 * Math.PI * i / (N - 1))
                                - a3 * (float)Math.Cos(6 * Math.PI * i / (N - 1))
                                + a4 * (float)Math.Cos(8 * Math.PI * i / (N - 1));

                // 将窗函数乘到数据上
                data[i] *= window;
            }
        }

        /// <summary>
        /// 应用汉明窗 (Hamming Window)。
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        public static void ApplyHammingWindow(Complex[] data)
        {
            int N = data.Length;

            // 遍历每个样本，应用汉明窗
            for (int i = 0; i < N; i++)
            {
                // 汉明窗的公式
                float window = 0.54f - 0.46f * (float)Math.Cos(2 * (float)Math.PI * i / (N - 1));

                // 将窗函数乘到数据上
                data[i] *= window;
            }
        }

    }
}
