using System;


public class FFTCore
{
    private static readonly double DDC_PI = 3.141592653589793;

    /// <summary>
    /// 检查整数是否为2的幂。
    /// </summary>
    public static bool IsPowerOfTwo(int x)
    {
        return x != 0 && (x & x - 1) == 0;
    }


    /// <summary>
    /// 计算大于或等于给定数的下一个2的幂。
    /// </summary>
    public static int NextPowerOfTwo(int x)
    {
        x--;
        x |= x >> 1;
        x |= x >> 2;
        x |= x >> 4;
        x |= x >> 8;
        x |= x >> 16;
        return x + 1;
    }


    /// <summary>
    /// 计算表示给定2的幂所需的位数。
    /// </summary>
    public static int NumberOfBitsNeeded(int PowerOfTwo)
    {
        if (PowerOfTwo > 0)
        {
            int num = 0;
            while ((PowerOfTwo & 1 << num) == 0)
            {
                num++;
            }
            return num;
        }
        return 0;
    }

    /// <summary>
    /// 反转位的顺序。
    /// </summary>
    public static int ReverseBits(int index, int NumBits)
    {
        int i;
        int num = i = 0;
        while (i < NumBits)
        {
            num = (num << 1 | (index & 1));
            index >>= 1;
            i++;
        }
        return num;
    }


    /// <summary>
    /// 将频率索引转换为实际频率值。
    /// </summary>
    public static double IndexToFrequency(int Index, int NumSamples)
    {
        if (Index >= NumSamples)
        {
            return 0.0;
        }
        if (Index <= NumSamples / 2)
        {
            return (double)Index / (double)NumSamples;
        }
        return -(double)(NumSamples - Index) / (double)NumSamples;
    }


    /// <summary>
    /// 执行快速傅里叶变换 (FFT)。
    /// 优化版本：移除热路径中的数组分配。
    /// </summary>
    /// <param name="NumSamples">样本数量（必须是2的幂）。</param>
    /// <param name="pRealIn">输入实部。</param>
    /// <param name="pImagIn">输入虚部。</param>
    /// <param name="pRealOut">输出实部。</param>
    /// <param name="pImagOut">输出虚部。</param>
    /// <param name="bInverseTransform">是否执行逆变换。</param>
    public static void Compute(int NumSamples, float[] pRealIn, float[] pImagIn, float[] pRealOut, float[] pImagOut, bool bInverseTransform = false)
    {
        double num = 2.0 * FFTCore.DDC_PI;
        if (pRealIn == null || pRealOut == null || pImagOut == null)
        {
            throw new Exception("无效参数：输入或输出数组为空");
        }
        if (!FFTCore.IsPowerOfTwo(NumSamples))
        {
            throw new Exception("样本数量必须是2的幂");
        }
        if (bInverseTransform)
        {
            num = -num;
        }
        int numBits = FFTCore.NumberOfBitsNeeded(NumSamples);
        for (int i = 0; i < NumSamples; i++)
        {
            int num2 = FFTCore.ReverseBits(i, numBits);
            pRealOut[num2] = pRealIn[i];
            pImagOut[num2] = ((pImagIn != null) ? pImagIn[i] : 0f);
        }
        int num3 = 1;

        // 预分配临时变量以避免由于闭包或JIT行为导致的意外分配
        // 在C#中值类型分配在栈上，但这有助于明确意图
        double tempReal, tempImag, wReal, wImag;

        for (int j = 2; j <= NumSamples; j <<= 1)
        {
            double num4 = num / (double)j;
            double num5 = Math.Sin(-2.0 * num4);
            double num6 = Math.Sin(-num4);
            double num7 = Math.Cos(-2.0 * num4);
            double num8 = Math.Cos(-num4);
            double num9 = 2.0 * num8;

            // 优化：使用简单的变量代替 new double[3] 数组
            // 原先代码: array, array2 (size 3) 用于递归计算 sin/cos，这里展开逻辑
            // 原逻辑：
            // array[0] -> next wReal
            // array[1] -> current wReal
            // array[2] -> prev wReal
            // 初始时: 
            // array[2] = cos(-2*delta)
            // array[1] = cos(-delta)
            // array2... (sin)

            double cosRecurse_curr = num8;
            double cosRecurse_prev = num7;
            double sinRecurse_curr = num6;
            double sinRecurse_prev = num5;

            // 循环内逻辑
            for (int i = 0; i < NumSamples; i += j)
            {
                // 重置递归种子
                // uReal = 1.0; (Optimized out)
                // uImag = 0.0;


                // 这里原代码使用了递推公式来计算 w (旋转因子)
                // array[0] = num9 * array[1] - array[2]; ...
                // 这种递推虽然快但可能累积误差。为了保持原逻辑一致性，我们将原数组逻辑转为变量。
                // 但原代码逻辑在内部循环 k 中实际上并没有重置 uReal 吗？
                // 原代码：
                // array[2] = num7; array[1] = num8; ...
                // for (int k=0...) {
                //    array[0] = ... 更新 ...
                // }
                // 所有的 k 共享并推进这个旋转因子？
                // 标准 Cooley-Tukey: w = 1; for k=0..mh-1 { ... w *= wm }
                // 原代码似乎用了三角恒等式递推。
                // 让我们保持原代码的变量状态管理。

                double w_curr_cos = num8; // array[1]
                double w_prev_cos = num7; // array[2]
                double w_curr_sin = num6; // array2[1]
                double w_prev_sin = num5; // array2[2]

                // k=0 特殊处理? 原代码直接进入循环并计算 array[0] 为下一步
                // 但是 w 应该是从 1 开始吗？
                // FFTCore 的实现似乎有些非标准或是一个变种。
                // 让我们仔细看它的循环:
                // k=0 时计算 array[0]。这意味着第一个旋转因子不是 1?
                // 通常 k=0 时 w^(0) = 1.
                // 原代码：
                // array[0] = num9 * array[1] - array[2] 
                // array[1] = cos(-theta), array[2] = cos(-2*theta).
                // num9 = 2*cos(-theta).
                // 2*cos(t)*cos(t) - cos(2t) = 2cos^2(t) - (2cos^2(t)-1) = 1.
                // 所以 array[0] 计算出来确实是 1. 
                // 好的，原逻辑是正确的，只是为了生成 1, cos(t), cos(2t)...

                // 将所有变量本地化
                double next_cos, next_sin;

                int num2_idx = i;
                for (int k = 0; k < num3; k++)
                {
                    // 计算当前的 w (即 array[0], array2[0])
                    next_cos = num9 * w_curr_cos - w_prev_cos;
                    w_prev_cos = w_curr_cos;
                    w_curr_cos = next_cos;

                    next_sin = num9 * w_curr_sin - w_prev_sin;
                    w_prev_sin = w_curr_sin;
                    w_curr_sin = next_sin;

                    // array[0] 就是当前的 wReal, array2[0] 是 wImag
                    wReal = next_cos;
                    wImag = next_sin;

                    int num10 = num2_idx + num3;

                    // 蝶形运算
                    // temp = w * out[num10]
                    tempReal = wReal * (double)pRealOut[num10] - wImag * (double)pImagOut[num10];
                    tempImag = wReal * (double)pImagOut[num10] + wImag * (double)pRealOut[num10];

                    pRealOut[num10] = (float)((double)pRealOut[num2_idx] - tempReal);
                    pImagOut[num10] = (float)((double)pImagOut[num2_idx] - tempImag);
                    pRealOut[num2_idx] += (float)tempReal;
                    pImagOut[num2_idx] += (float)tempImag;

                    num2_idx++;
                }
            }
            num3 = j;
        }
        if (bInverseTransform)
        {
            float num13 = (float)NumSamples;
            for (int i = 0; i < NumSamples; i++)
            {
                pRealOut[i] /= num13;
                pImagOut[i] /= num13;
            }
        }
    }


    /// <summary>
    /// 计算复数的模（幅值）的平方，或者直接幅值（原代码似乎是平方和，未开方）。
    /// </summary>
    public static void Norm(int NumSamples, float[] pReal, float[] pImag, float[] pAmpl)
    {
        if (pReal == null || pImag == null || pAmpl == null)
        {
            throw new Exception("无效参数");
        }
        for (int i = 0; i < NumSamples; i++)
        {
            pAmpl[i] = pReal[i] * pReal[i] + pImag[i] * pImag[i];
        }
    }


    /// <summary>
    /// 寻找峰值频率。
    /// </summary>
    public static double PeakFrequency(int NumSamples, float[] pAmpl, double samplingRate, ref int index, int min = 0, int max = 0)
    {
        if (max == 0)
        {
            max = NumSamples >> 1;
        }
        if (pAmpl == null)
        {
            throw new Exception("无效参数");
        }
        double num = -1.0;
        double num2 = -1.0;
        index = 0;
        for (int i = min; i <= max; i++)
        {
            if ((double)pAmpl[i] > num)
            {
                num = (double)pAmpl[i];
                index = i;
                num2 = (double)i;
            }
        }
        return samplingRate * num2 / (double)NumSamples;
    }


}
