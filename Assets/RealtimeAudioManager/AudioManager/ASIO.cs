using NAudio.Wave;
using System;

namespace AudioManager
{
    /// <summary>
    /// 处理 ASIO (Audio Stream Input/Output) 音频接口的类。
    /// 提供低延迟的音频捕获和回放功能。
    /// </summary>
    public class ASIO
    {
        private AsioOut? _asioOut;               // ASIO 输出
        private BufferedWaveProvider _waveProvider;
        private int _sampleRate;
        private string _asioDriverName;

        /// <summary>
        /// 定义数据接收时的委托。
        /// </summary>
        /// <param name="buffer">接收到的音频数据缓冲区。</param>
        /// <param name="validLength">有效数据的长度。</param>
        public delegate void OnDataRecevice(float[] buffer, int validLength);

        /// <summary>
        /// 数据接收事件回调。
        /// </summary>
        public OnDataRecevice? onDataRecevice;

        /// <summary>
        /// 初始化 ASIO 类的新实例。
        /// </summary>
        /// <param name="asioDriverName">ASIO 驱动程序名称。</param>
        /// <param name="sampleRate">采样率。</param>
        public ASIO(string asioDriverName, int sampleRate = 48000)
        {
            _sampleRate = sampleRate;
            _asioDriverName = asioDriverName;

            // 初始化缓冲区提供者
            _waveProvider = new BufferedWaveProvider(new WaveFormat(_sampleRate, 16, 2))
            {
                DiscardOnBufferOverflow = false
            };

            try
            {
                _asioOut = new AsioOut(_asioDriverName);
                _asioOut.AudioAvailable += OnAudioAvailable;
            }
            catch (Exception)
            {
                throw; // 原意是重新抛出
            }
        }

        private float[]? _inputBuffer; // 复用缓冲区

        /// <summary>
        /// ASIO音频数据可用回调。
        /// </summary>
        private void OnAudioAvailable(object? sender, AsioAudioAvailableEventArgs e)
        {
            // 计算需要的总大小
            int neededSize = e.SamplesPerBuffer * e.InputBuffers.Length;

            // 确保复用缓冲区足够
            if (_inputBuffer == null || _inputBuffer.Length < neededSize)
            {
                _inputBuffer = new float[neededSize];
            }

            // 获取数据到复用缓冲区
            // GetAsInterleavedSamples 写入到 buffer 并返回实际写入的样本数
            int inputSize = e.GetAsInterleavedSamples(_inputBuffer);

            // 优化：不再调整数组大小 (Array.Resize 会产生新分配)
            // 直接传递有效长度

            if (this.onDataRecevice != null)
            {
                onDataRecevice(_inputBuffer, inputSize);
            }
        }

        /// <summary>
        /// 获取输入缓冲区（直接引用，请谨慎使用）。
        /// </summary>
        public float[]? inputBuffer
        {
            get
            {
                return this._inputBuffer;
            }
        }

        /// <summary>
        /// 获取 AsioOut 实例。
        /// </summary>
        public AsioOut? asioOut
        {
            get
            {
                return _asioOut;
            }
        }

        /// <summary>
        /// 停止 ASIO 驱动。
        /// </summary>
        public void Stop()
        {
            if (_asioOut != null) _asioOut.Dispose();
        }

        /// <summary>
        /// 开始从指定输入通道偏移播放。
        /// </summary>
        /// <param name="inputChannelOffset">输入通道偏移量。</param>
        public void Play(int inputChannelOffset)
        {
            if (_asioOut != null) _asioOut.Dispose();
            try
            {
                _asioOut = new AsioOut(_asioDriverName);

                _asioOut.AudioAvailable += OnAudioAvailable;
                _asioOut.InputChannelOffset = inputChannelOffset;

                _asioOut.InitRecordAndPlayback(_waveProvider, 2, _sampleRate);
                _asioOut.Play();
            }
            catch (Exception)
            {
                _asioOut?.Dispose();
            }
        }

        /// <summary>
        /// 获取所有输入通道名称。
        /// </summary>
        public string[] GetAllInputChannel()
        {
            if (_asioOut == null) return new string[0];
            string[] inputChannelList = new string[_asioOut.DriverInputChannelCount];
            for (int i = 0; i < inputChannelList.Length; i++)
            {
                inputChannelList[i] = _asioOut.AsioInputChannelName(i);
            }
            return inputChannelList;
        }

        /// <summary>
        /// 获取所有输出通道名称。
        /// </summary>
        public string[] GetAllOutputChannel()
        {
            if (_asioOut == null) return new string[0];
            string[] outputChannelList = new string[_asioOut.DriverOutputChannelCount];
            for (int i = 0; i < outputChannelList.Length; i++)
            {
                outputChannelList[i] = _asioOut.AsioOutputChannelName(i);
            }
            return outputChannelList;
        }

        /// <summary>
        /// 获取系统上所有可用的 ASIO 驱动名称。
        /// </summary>
        public static string[] GetAllAsioDevice()
        {
            return AsioOut.GetDriverNames();
        }
    }
}
