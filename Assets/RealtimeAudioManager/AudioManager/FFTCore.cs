using System;
using System.Numerics;

namespace AudioManager
{
    public static class FFTCore
    {

        #region Bit Utilities
        
        /// <summary>检查整数是否为2的幂。</summary>
        public static bool IsPowerOfTwo(int x) => x != 0 && (x & (x - 1)) == 0;

        /// <summary>计算大于或等于给定数的下一个2的幂（向上取整到 2^n）。</summary>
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

 
        #endregion

        #region Frequency Utilities
        
        /// <summary>
        /// 将 FFT bin 索引转为归一化频率 [-0.5, 0.5)，单位"周期/采样"。
        /// 0~N/2 为正频率，N/2+1~N-1 折回负频率（实数 FFT 的共轭镜像区）。
        /// 要 Hz 请用 BinToHz，别用这个。
        /// </summary>
        public static double IndexToFrequency(int index, int numSamples)
        {
            if (index >= numSamples) return 0.0;
            return index <= numSamples / 2
                ? (double)index / numSamples
                : -(double)(numSamples - index) / numSamples;
        }

        /// <summary>
        /// 在幅度谱 amplitudes[minBin..maxBin] 里找峰值，返回对应 Hz。
        /// amplitudes 通常是 ComputeMagnitudeSquared 算出的能量谱。
        /// peakIndex 输出峰值 bin 索引，便于外面再取幅度/相位。
        /// maxBin=0 时默认看 0~N/2（实数 FFT 正频率区）。
        /// </summary>
        public static double PeakFrequency(int numSamples, float[] amplitudes, double samplingRate, 
                                        ref int peakIndex, int minBin = 0, int maxBin = 0)
        {
            if (amplitudes == null) throw new ArgumentNullException(nameof(amplitudes));
            
            maxBin = (maxBin == 0) ? numSamples >> 1 : maxBin;
            double peakAmplitude = -1.0;
            peakIndex = 0;

            for (int i = minBin; i <= maxBin; i++)
            {
                if (amplitudes[i] > peakAmplitude)
                {
                    peakAmplitude = amplitudes[i];
                    peakIndex = i;
                }
            }
            return samplingRate * peakIndex / numSamples;
        }

        #endregion

        #region FFT Implementations
        
        /// <summary>
        /// 执行FFT - Complex 版本（in-place，与 ComputeEx/CalculateFFT 逐行对齐）。
        /// data 既是输入也是输出：输入时 data[i] = 时域采样（imag 通常为 0），
        /// 输出时 data[i] = 频域复数（实部+虚部）。
        /// inverse=false 正变换（时域→频域），inverse=true 逆变换（会 /N 归一化）。
        /// </summary>
        public static void Compute(
            Complex[] data,
            bool inverse = false)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            int n = data.Length;
            if (!IsPowerOfTwo(n)) throw new ArgumentException("样本数量必须是2的幂");

            // 1. 位反转 —— 和 ComputeEx / CalculateFFT 完全一样
            int j = 0;
            for (int i = 0; i < n - 1; i++)
            {
                if (i < j)
                {
                    var tmp = data[i];
                    data[i] = data[j];
                    data[j] = tmp;
                }
                int k = n >> 1;
                while (k <= j)
                {
                    j -= k;
                    k >>= 1;
                }
                j += k;
            }

            // 2. 蝶形 —— 和 ComputeEx 逐行对齐，只加 inverse 切换
            int m = (int)Math.Log(n, 2);
            for (int s = 1; s <= m; s++)
            {
                int mh = 1 << (s - 1);
                int len = 1 << s;

                // ⭐ 用 Math.PI，不用 DDC_PI；写法对齐 ComputeEx
                double theta = (inverse ? 2.0 : -2.0) * Math.PI / len;
                Complex wm = new Complex(Math.Cos(theta), Math.Sin(theta));

                for (int block = 0; block < n; block += len)
                {
                    Complex w = new Complex(1.0, 0.0);
                    for (int r = 0; r < mh; r++)
                    {
                        var t = w * data[block + r + mh];
                        var u = data[block + r];
                        data[block + r] = u + t;
                        data[block + r + mh] = u - t;
                        w = w * wm;
                    }
                }
            }

             double scale = 1.0 / n;  //归一化
            for (int i = 0; i < n; i++)
            {
                var c = data[i];
                data[i] = new Complex(c.Real * scale, c.Imaginary * scale);
            }
        }


        public static void Compute(
            Complex[] data,
            WindowType windowType,
            int windowParam = 0)
        {
            Window.ApplyWindow(data,windowType,windowParam);
            Compute( data, inverse: false);
        }
        /// <summary>
        /// 执行FFT - 浮点版本（壳，内部拼 Complex[] 后调 Complex 版 Compute）。
        /// real = 时域采样值；imag 可为 null（当全 0，实数信号标准用法）。
        /// tmp 外部复用用的 Complex[]，null/长度不够时壳内自动 new。
        /// 计算完把结果拆回 real/imag（imag==null 时只写 real）。
        /// </summary>
        public static void Compute(float[] real, float[] imag,
                          bool inverse = false,
                          Complex[]? tmp = null)
        {
            if (real == null) throw new ArgumentNullException(nameof(real));
            int n = real.Length;
            if (imag == null)
            {
                // imag 没传 → 当全 0，不另建数组，拼 Complex 时直接 new Complex(real[i], 0)
            }
            else if (imag.Length != n)
                throw new ArgumentException("real 和 imag 长度必须一致");

            if (!IsPowerOfTwo(n))
                throw new ArgumentException("长度必须是2的幂");

            // tmp 没传 / 长度不够 → 壳自己 new
            if (tmp == null || tmp.Length < n)
                tmp = new Complex[n];

            // 拼 Complex：imag == null 时虚部直接 0
            if (imag == null)
                for (int i = 0; i < n; i++) tmp[i] = new Complex(real[i], 0);
            else
                for (int i = 0; i < n; i++) tmp[i] = new Complex(real[i], imag[i]);

            Compute(tmp, inverse);   // 调已验证的 Complex 版

            // 拆回
            if (imag == null)
            {
                for (int i = 0; i < n; i++)
                    real[i] = (float)tmp[i].Real;
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    real[i] = (float)tmp[i].Real;
                    imag[i] = (float)tmp[i].Imaginary;
                }
            }
        }



        #endregion

        #region Helper Methods

        /// <summary>
        /// 把 FFT bin 索引转成实际频率 (Hz)。
        /// 实数 FFT 只看 0~N/2，N/2+1~N-1 是共轭镜像（这里折回负频率返回）。
        /// 只看正频率区用 BinToHzPositive 更直观。
        /// </summary>
        public static double BinToHz(int bin, int fftSize, double samplingRate)
        {
            if (bin < 0 || bin >= fftSize) return 0.0;
            if (bin <= fftSize / 2)
                return bin * samplingRate / fftSize;
            else
                return -(fftSize - bin) * samplingRate / fftSize;
        }

       
        
        public static void Do20Log10(Complex[] data,out float[]amp)
        {
            var tmp = new float[data.Length]; 
            for (int i = 0; i < data.Length; i++)
            {
                tmp[i] =  data[i].Magnitude > 0  ?  20f * (float)Math.Log10(data[i].Magnitude): -100f ; 
            }
            amp = tmp;
        }

        public static void Do20Log10(float[] data,out float[]amp)
        {
            var tmp = new float[data.Length]; 
            for (int i = 0; i < data.Length; i++)
            {
                tmp[i] =  data[i] > 0  ?  20f * (float)Math.Log10(data[i]): -100f ; 
            }
            amp = tmp;
        }


        public static void GetData(Complex[] data,out float[]amp)
        {
            var tmp = new float[data.Length]; 
            for (int i = 0; i < data.Length; i++)
            {
                tmp[i] = (float)data[i].Magnitude;
            }
            amp = tmp;
        }
        /// <summary>
        /// 计算幅度平方（能量谱）magnitudeSquared[i] = re[i]² + im[i]²。
        /// 未开方，找峰/画频谱够用；要 dB 需 10*log10，要线性幅度需 sqrt。
        /// 实数 FFT 只看 0~N/2，N/2+1~N-1 是镜像。
        /// </summary>
        public static void ComputeMagnitudeSquared(int numSamples, 
                                                float[] real, float[] imag, 
                                                float[] magnitudeSquared)
        {
            if (real == null || imag == null || magnitudeSquared == null)
                throw new ArgumentNullException(nameof(real));
            
            for (int i = 0; i < numSamples; i++)
            {
                magnitudeSquared[i] = real[i] * real[i] + imag[i] * imag[i];
            }
        }
        
        #endregion
    }
}