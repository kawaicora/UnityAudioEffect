using NAudio.CoreAudioApi;
using NAudio.Wave;
using System;
using System.Linq;

namespace AudioManager
{
    /// <summary>
    /// 处理 WASAPI（Windows Audio Session API）音频捕获和回放的类。
    /// 支持系统音频环路捕获（Loopback）和播放。
    /// </summary>
    public class WASAPI
    {
        private WasapiCapture _wasapiCapture;
        private WasapiOut _wasapiOut;
        private BufferedWaveProvider _waveProvider;
        private int _sampleRate;
        private MMDevice? _device;

        /// <summary>
        /// 定义数据接收时的委托。
        /// </summary>
        /// <param name="buffer">接收到的音频数据缓冲区（可能复用，仅前 validLength 个数据有效）。</param>
        /// <param name="validLength">有效数据的长度。</param>
        public delegate void OnDataRecevice(float[] buffer, int validLength);

        /// <summary>
        /// 数据接收事件回调。
        /// </summary>
        public OnDataRecevice? onDataRecevice;
        WaveFormat waveFormat;

        // 复用缓冲区以避免GC
        private float[]? _reusableBuffer;

        /// <summary>
        /// 初始化 WASAPI 类的新实例。
        /// </summary>
        /// <param name="deviceName">设备名称。如果为空，则使用默认多媒体设备。</param>
        /// <param name="sampleRate">采样率，默认为 48000Hz。</param>
        public WASAPI(string deviceName, int sampleRate = 48000)
        {
            _sampleRate = sampleRate;

            // 创建 WaveFormat 实例
            // 注意：WasapiCapture 通常使用设备自身的 MixFormat。
            // 这里我们尽量匹配请求的采样率，使用 IEEE Float 格式以便后续处理。
            waveFormat = KeyWaveFormat(_sampleRate);

            if (deviceName == "")
            {
                var deviceEnumerator = new MMDeviceEnumerator();
                _device = deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.All, Role.Multimedia);
            }
            else
            {
                _device = GetMMDeviceByName(deviceName);
            }

            if (_device == null)
            {
                var deviceEnumerator = new MMDeviceEnumerator();
                _device = deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            }

            // 初始化 WASAPI 捕获
            _wasapiCapture = new WasapiCapture(_device);
            _wasapiCapture.DataAvailable += OnDataAvailable;

            // 初始化缓冲区提供者
            _waveProvider = new BufferedWaveProvider(waveFormat)
            {
                DiscardOnBufferOverflow = true
            };

            // 初始化 WASAPI 输出 (Shared Mode)
            _wasapiOut = new WasapiOut(_device, AudioClientShareMode.Shared, false, 100);
        }

        /// <summary>
        /// 创建 IEEE 浮点 WaveFormat。
        /// </summary>
        /// <param name="sampleRate">采样率。</param>
        /// <returns>WaveFormat 实例。</returns>
        private WaveFormat KeyWaveFormat(int sampleRate)
        {
            return WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
        }

        /// <summary>
        /// 当音频数据可用时调用的处理方法。
        /// 负责将字节数据转换为浮点数组，并通过回调传递。
        /// 已优化为零 GC 分配。
        /// </summary>
        /// <param name="sender">事件源。</param>
        /// <param name="e">包含音频数据的事件参数。</param>
        private void OnDataAvailable(object sender, WaveInEventArgs e)
        {
            byte[] buffer = e.Buffer;
            int bytesRecorded = e.BytesRecorded;

            // 获取捕获设备的实际格式
            var captureFormat = _wasapiCapture.WaveFormat;

            // 计算所需的浮点样本数
            int bytesPerSample = captureFormat.BitsPerSample / 8;
            int samplesNeeded = bytesRecorded / bytesPerSample;

            // 确保复用缓冲区足够大
            if (_reusableBuffer == null || _reusableBuffer.Length < samplesNeeded)
            {
                // 扩容稍微留有余地，避免频繁调整
                int newSize = Math.Max(samplesNeeded, _reusableBuffer?.Length * 2 ?? samplesNeeded);

                // 限制最大 buffer 大小防止意外内存占用，例如 32k
                if (newSize < 4096) newSize = 4096;

                _reusableBuffer = new float[newSize];
            }

            int samplesRead = 0;

            if (captureFormat.Encoding == WaveFormatEncoding.IeeeFloat)
            {
                for (int i = 0; i < bytesRecorded; i += 4)
                {
                    _reusableBuffer[samplesRead++] = BitConverter.ToSingle(buffer, i);
                }
            }
            else if (captureFormat.Encoding == WaveFormatEncoding.Pcm)
            {
                // 处理 16-bit PCM
                if (captureFormat.BitsPerSample == 16)
                {
                    for (int i = 0; i < bytesRecorded; i += 2)
                    {
                        short sample = BitConverter.ToInt16(buffer, i);
                        _reusableBuffer[samplesRead++] = sample / 32768f;
                    }
                }
                // 如果需要支持其他 PCM 格式可在此扩展
            }

            // 触发回调，传递复用数组和有效长度
            // 注意：接收方必须使用 validLength，不能依赖 buffer.Length
            if (onDataRecevice != null)
            {
                onDataRecevice(_reusableBuffer, samplesRead);
            }
        }

        /// <summary>
        /// 获取 WasapiOut 输出对象。
        /// </summary>
        public WasapiOut wasapiOut
        {
            get { return _wasapiOut; }
        }

        /// <summary>
        /// 停止录制和播放。
        /// </summary>
        public void Stop()
        {
            _wasapiCapture.StopRecording();
            _wasapiOut.Stop();
        }

        /// <summary>
        /// 开始录制和播放。
        /// </summary>
        public void Play()
        {
            _wasapiCapture.StartRecording();
            _wasapiOut.Play();
        }

        /// <summary>
        /// 获取所有活动的 WASAPI 音频设备名称。
        /// </summary>
        /// <returns>设备名称数组。</returns>
        public static string[] GetAllWASAPIDevices()
        {
            try
            {
                var deviceEnumerator = new MMDeviceEnumerator();
                var deviceEnumeratorArray = deviceEnumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active).ToArray();

                string[] devices = new string[deviceEnumeratorArray.Length];
                for (int i = 0; i < deviceEnumeratorArray.Length; i++)
                {
                    devices[i] = deviceEnumeratorArray[i].FriendlyName;
                }
                return devices;
            }
            catch (Exception)
            {
                throw;
            }
        }

        /// <summary>
        /// 根据名称获取 MMDevice对象。
        /// </summary>
        /// <param name="deviceName">设备友好的名称。</param>
        /// <returns>MMDevice 对象，如果未找到则返回 null。</returns>
        public MMDevice? GetMMDeviceByName(string deviceName)
        {
            try
            {
                var deviceEnumerator = new MMDeviceEnumerator();
                var deviceEnumeratorArray = deviceEnumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active);
                foreach (var device in deviceEnumeratorArray)
                {
                    if (device.FriendlyName == deviceName)
                    {
                        return device;
                    }
                }
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
