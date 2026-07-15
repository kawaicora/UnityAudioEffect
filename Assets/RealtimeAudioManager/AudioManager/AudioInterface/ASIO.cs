using NAudio.Wave;
using NAudio.Wave.Asio;
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AudioManager
{
    public class ASIO : IDisposable
    {
        private AsioOut? _asioOut;
        private readonly string _asioDriverName;
        private readonly int _sampleRate;
        private int _framesPerBuffer;

        // ===== 双缓冲桥（ASIO 回调线程 → 业务线程）=====
        private class Frame
        {
            public float[] data = Array.Empty<float>();
            public int valid;
            public float[]? tmpL, tmpR;
            public int[]? tmpIntL, tmpIntR;
            public short[]? tmpShortL, tmpShortR;
            public bool initialized;
        }
        private readonly Frame _fa = new(), _fb = new();
        private Frame? _wb, _rb;
        private volatile int _hasNew;

        /// <summary>LRLR 交错，归一化 [-1,1]</summary>
        public float[]? InputBuffer => _rb?.data;
        public int InputValid => _rb?.valid ?? 0;

        /// <summary>ASIO 缓冲区帧数（驱动决定）</summary>
        public int FramesPerBuffer => _framesPerBuffer;

        /// <summary>输入通道数</summary>
        public int InputChannelCount => _asioOut?.DriverInputChannelCount ?? 0;

        /// <summary>输出通道数</summary>
        public int OutputChannelCount => _asioOut?.DriverOutputChannelCount ?? 0;

        public delegate void OnDataRecevice(float[] buffer, int validLength);
        public OnDataRecevice? onDataRecevice;

        public ASIO(string asioDriverName, int sampleRate = 48000)
        {
            _asioDriverName = asioDriverName;
            _sampleRate = sampleRate;
            _wb = _fa;
            _rb = _fb;
        }

        private void OnAudioAvailable(object? sender, AsioAudioAvailableEventArgs e)
        {
            int phyCh = e.InputBuffers.Length;
            if (phyCh < 2)
            {
                return;
            }

    
            int L = 0;
            int R = 1; // 不需要Clamp，越界直接报错
            int spb = e.SamplesPerBuffer;


            var wb = _wb;
            if (wb == null || !wb.initialized || wb.data.Length < spb * 2)
                return; // ✅ 防止回调早于 Init 完成

            // ✅ 关键修复2：确保临时数组存在
            EnsureFrameBuffers(wb, spb);

            if (phyCh == 2)
            {
                // 标准2通道，无offset，直接用NAudio内置（最快、最安全）
                wb.valid = e.GetAsInterleavedSamples(wb.data);
            }
            else
            {
                // 多通道或offset → 手动抽L/R
                ReadAndNormalizeChannel(e.InputBuffers[L], wb.tmpL!, spb, e.AsioSampleType);
                ReadAndNormalizeChannel(e.InputBuffers[R], wb.tmpR!, spb, e.AsioSampleType);

                int idx = 0;
                for (int i = 0; i < spb; i++)
                {
                    wb.data[idx++] = wb.tmpL![i];
                    wb.data[idx++] = wb.tmpR![i];
                }
                wb.valid = idx;
            }

            // 无锁双缓冲交换
            _rb = wb;
            _wb = (_wb == _fa) ? _fb : _fa;
            Volatile.Write(ref _hasNew, 1);

            onDataRecevice?.Invoke(_rb.data, _rb.valid);
        }

        private static void ReadAndNormalizeChannel(
            IntPtr src, float[] dst, int count, AsioSampleType type)
        {
            switch (type)
            {
                case AsioSampleType.Float32LSB:
                    Marshal.Copy(src, dst, 0, count);
                    break;

                case AsioSampleType.Int32LSB:
                    int[] tmpInt = new int[count];
                    Marshal.Copy(src, tmpInt, 0, count);
                    for (int i = 0; i < count; i++)
                        dst[i] = tmpInt[i] / 2.1474836E+09f;
                    break;

                case AsioSampleType.Int24LSB:
                    int[] tmpInt24 = new int[count];
                    Marshal.Copy(src, tmpInt24, 0, count);
                    for (int i = 0; i < count; i++)
                        dst[i] = tmpInt24[i] / 8388608f;
                    break;

                case AsioSampleType.Int16LSB:
                    short[] tmpShort = new short[count];
                    Marshal.Copy(src, tmpShort, 0, count);
                    for (int i = 0; i < count; i++)
                        dst[i] = tmpShort[i] / 32767f;
                    break;

                default:
                    throw new NotSupportedException($"不支持的ASIO样本类型: {type}");
            }
        }

        private static void EnsureFrameBuffers(Frame f, int spb)
        {
            if (f.tmpL == null || f.tmpL.Length < spb)
            {
                f.tmpL = new float[spb];
                f.tmpR = new float[spb];
                f.tmpIntL = new int[spb];
                f.tmpIntR = new int[spb];
                f.tmpShortL = new short[spb];
                f.tmpShortR = new short[spb];
            }
        }

        public void Play(int inputChannelOffset)
        {
            Stop();

            _asioOut = new AsioOut(_asioDriverName);
            _asioOut.AudioAvailable += OnAudioAvailable;
            _asioOut.InputChannelOffset = inputChannelOffset;

            // ASIO 要求 Init 一个 WaveProvider（我们不用输出）
            var dummy = new BufferedWaveProvider(
                WaveFormat.CreateIeeeFloatWaveFormat(_sampleRate, 2));

            _asioOut.InitRecordAndPlayback(dummy, 2, _sampleRate);

            _framesPerBuffer = _asioOut.FramesPerBuffer;

            // ✅ 关键修复3：在 Play() 里初始化 Frame，确保回调线程安全
            InitFrameBuffers(_fa, _framesPerBuffer);
            InitFrameBuffers(_fb, _framesPerBuffer);

            _asioOut.Play();
        }

        private static void InitFrameBuffers(Frame f, int spb)
        {
            f.data = new float[spb * 2];
            f.tmpL = new float[spb];
            f.tmpR = new float[spb];
            f.tmpIntL = new int[spb];
            f.tmpIntR = new int[spb];
            f.tmpShortL = new short[spb];
            f.tmpShortR = new short[spb];
            f.initialized = true;
        }

        public void Stop()
        {
            _asioOut?.Dispose();
            _asioOut = null;
        }

        public void Dispose() => Stop();

        #region 设备枚举
        public static string[] GetAllAsioDevice()
            => AsioOut.GetDriverNames();

        public string[] GetAllInputChannel()
        {
            if (_asioOut != null)
            {
                var a = new string[_asioOut.DriverInputChannelCount];
                for (int i = 0; i < a.Length; i++)
                    a[i] = _asioOut.AsioInputChannelName(i);
                return a;
            }

            using var tmp = new AsioOut(_asioDriverName);
            var r = new string[tmp.DriverInputChannelCount];
            for (int i = 0; i < r.Length; i++)
                r[i] = tmp.AsioInputChannelName(i);
            return r;
        }

        public string[] GetAllOutputChannel()
        {
            if (_asioOut != null)
            {
                var a = new string[_asioOut.DriverOutputChannelCount];
                for (int i = 0; i < a.Length; i++)
                    a[i] = _asioOut.AsioOutputChannelName(i);
                return a;
            }

            using var tmp = new AsioOut(_asioDriverName);
            var r = new string[tmp.DriverOutputChannelCount];
            for (int i = 0; i < r.Length; i++)
                r[i] = tmp.AsioOutputChannelName(i);
            return r;
        }
        #endregion
    }
}