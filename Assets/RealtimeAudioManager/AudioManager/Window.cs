using System;
using System.Numerics;

namespace AudioManager
{
    public enum WindowType
    {
        None,
        RectangularWindow,
        GaussianWindow,
        KaiserWindow,
        FlattopWindow,
        HammingWindow
    }

    /// <summary>
    /// 提供各种窗函数的类，用于信号处理。
    /// 可以减少频谱泄漏。所有计算使用 double 精度。
    /// </summary>
    public static class Window
    {
        private const double TwoPi = 2.0 * Math.PI;
        private const double FourPi = 4.0 * Math.PI;
        private const double SixPi = 6.0 * Math.PI;
        private const double EightPi = 8.0 * Math.PI;

        /// <summary>
        /// 应用高斯窗 (Gaussian Window)。
        /// 公式：w(n) = exp(-0.5 * ((n - (N-1)/2) / (sigma))^2)
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        /// <param name="sigma">标准差参数，默认 N/8。</param>
        public static void ApplyGaussianWindow(Complex[] data, double sigma = -1)
        {
            int N = data.Length;
            if (N <= 1) return;

            if (sigma <= 0) sigma = N / 8.0; // 默认 sigma
            double mean = (N - 1) / 2.0;
            double twoSigmaSquared = 2.0 * sigma * sigma;

            for (int i = 0; i < N; i++)
            {
                double nMinusMean = i - mean;
                double window = Math.Exp(-nMinusMean * nMinusMean / twoSigmaSquared);
                data[i] *= window;
            }
        }

        /// <summary>
        /// 应用凯泽窗 (Kaiser Window)。
        /// 公式：w(n) = I0(beta * sqrt(1 - (2n/(N-1) - 1)^2)) / I0(beta)
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        /// <param name="beta">Beta 参数，控制旁瓣衰减。默认 8.6（接近 Hamming）。</param>
        public static void ApplyKaiserWindow(Complex[] data, double beta = 8.6)
        {
            int N = data.Length;
            if (N <= 1) return;

            double denom = I0(beta);
            double factor = 2.0 / (N - 1);
            
            for (int i = 0; i < N; i++)
            {
                double x = factor * i - 1.0;
                double window = I0(beta * Math.Sqrt(1.0 - x * x)) / denom;
                data[i] *= window;
            }
        }

        /// <summary>
        /// 第一类修正贝塞尔函数 I0(x)，用于凯泽窗计算。
        /// 使用高效级数展开，最大迭代 100 次。
        /// </summary>
        public static double I0(double x)
        {
            double absX = Math.Abs(x);
            if (absX < 3.75)
            {
                // 多项式近似（Abramowitz and Stegun）
                double t = absX / 3.75;
                double t2 = t * t;
                return 1.0 + 3.5156229 * t2 + 3.0899424 * t2 * t2
                       + 1.2067492 * t2 * t2 * t2 + 0.2659732 * t2 * t2 * t2 * t2
                       + 0.0360768 * t2 * t2 * t2 * t2 * t2
                       + 0.0045813 * t2 * t2 * t2 * t2 * t2 * t2;
            }
            else
            {
                double t = 3.75 / absX;
                double result = Math.Exp(absX) / Math.Sqrt(absX) * 
                               (0.39894228 + 0.01328592 * t + 0.00225319 * t * t
                               - 0.00157565 * t * t * t + 0.00916281 * t * t * t * t
                               - 0.02057706 * t * t * t * t * t
                               + 0.02635537 * t * t * t * t * t * t
                               - 0.01647633 * t * t * t * t * t * t * t
                               + 0.00392377 * t * t * t * t * t * t * t * t);
                return x < 0 ? result : result;
            }
        }

        /// <summary>
        /// 应用平顶窗 (Flattop Window)。
        /// 公式：w(n) = a0 - a1*cos(2πn/(N-1)) + a2*cos(4πn/(N-1)) 
        ///               - a3*cos(6πn/(N-1)) + a4*cos(8πn/(N-1))
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        /// <param name="coeffs">5个系数 [a0, a1, a2, a3, a4]。默认使用常见系数。</param>
        public static void ApplyFlattopWindow(Complex[] data, double[]? coeffs = null)
        {
            int N = data.Length;
            if (N <= 1) return;

            double[] c = coeffs ?? new double[] { 1.0, 1.93, 1.29, 0.388, 0.032 };
            double scale = 1.0 / (N - 1);
            
            for (int i = 0; i < N; i++)
            {
                double phase1 = TwoPi * i * scale;
                double phase2 = phase1 * 2.0;
                double phase3 = phase1 * 3.0;
                double phase4 = phase1 * 4.0;
                
                double window = c[0]
                             - c[1] * Math.Cos(phase1)
                             + c[2] * Math.Cos(phase2)
                             - c[3] * Math.Cos(phase3)
                             + c[4] * Math.Cos(phase4);
                
                data[i] *= window;
            }
        }

        /// <summary>
        /// 应用汉明窗 (Hamming Window)。
        /// 公式：w(n) = 0.54 - 0.46 * cos(2πn/(N-1))
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        public static void ApplyHammingWindow(Complex[] data)
        {
            int N = data.Length;
            if (N <= 1) return;

            double scale = 1.0 / (N - 1);
            const double alpha = 0.54;
            const double beta = 0.46;
            
            for (int i = 0; i < N; i++)
            {
                double window = alpha - beta * Math.Cos(TwoPi * i * scale);
                data[i] *= window;
            }
        }

        /// <summary>
        /// 应用布莱克曼窗 (Blackman Window)。
        /// 公式：w(n) = 0.42 - 0.5*cos(2πn/(N-1)) + 0.08*cos(4πn/(N-1))
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        public static void ApplyBlackmanWindow(Complex[] data)
        {
            int N = data.Length;
            if (N <= 1) return;

            double scale = 1.0 / (N - 1);
            const double a0 = 0.42;
            const double a1 = 0.5;
            const double a2 = 0.08;
            
            for (int i = 0; i < N; i++)
            {
                double phase1 = TwoPi * i * scale;
                double phase2 = phase1 * 2.0;
                double window = a0 - a1 * Math.Cos(phase1) + a2 * Math.Cos(phase2);
                data[i] *= window;
            }
        }

        /// <summary>
        /// 应用矩形窗（无窗）。
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        public static void ApplyRectangularWindow(Complex[] data)
        {
            // 矩形窗 w(n) = 1，什么都不用做
        }

        /// <summary>
        /// 应用窗函数（根据 WindowType 枚举）。
        /// </summary>
        /// <param name="data">复数数据数组。</param>
        /// <param name="type">窗函数类型。</param>
        /// <param name="param">可选参数（如凯泽窗的 beta）。</param>
        public static void ApplyWindow(Complex[] data, WindowType type, double param = 0)
        {
            switch (type)
            {
                case WindowType.None:
                case WindowType.RectangularWindow:
                    ApplyRectangularWindow(data);
                    break;
                case WindowType.HammingWindow:
                    ApplyHammingWindow(data);
                    break;
                case WindowType.GaussianWindow:
                    ApplyGaussianWindow(data);
                    break;
                case WindowType.KaiserWindow:
                    ApplyKaiserWindow(data, param > 0 ? param : 8.6);
                    break;
                case WindowType.FlattopWindow:
                    ApplyFlattopWindow(data);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, null);
            }
        }

        /// <summary>
        /// 计算窗函数的相干增益（用于幅度校正）。
        /// </summary>
        public static double GetCoherentGain(WindowType type)
        {
            return type switch
            {
                WindowType.RectangularWindow => 1.0,
                WindowType.HammingWindow => 0.54,
                WindowType.GaussianWindow => 0.5, // 近似
                WindowType.KaiserWindow => 0.402, // beta=8.6
                WindowType.FlattopWindow => 1.0, // 平顶窗设计为幅度不变
                _ => 1.0
            };
        }

        /// <summary>
        /// 计算窗函数的噪声带宽（相对于矩形窗）。
        /// </summary>
        public static double GetNoiseBandwidth(WindowType type)
        {
            return type switch
            {
                WindowType.RectangularWindow => 1.0,
                WindowType.HammingWindow => 1.36,
                WindowType.GaussianWindow => 1.52,
                WindowType.KaiserWindow => 1.49, // beta=8.6
                WindowType.FlattopWindow => 3.77,
                _ => 1.0
            };
        }
    }
}