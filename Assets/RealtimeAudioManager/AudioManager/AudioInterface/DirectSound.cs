using NAudio.Wave;
using System;
using System.Collections.Generic;

namespace AudioManager
{
    /// <summary>
    /// 处理 DirectSound 音频捕获和回放的类。
    /// </summary>
    public class DirectSound
    {
        private WaveInEvent _waveIn;
        private DirectSoundOut _directSoundOut;
        private BufferedWaveProvider _waveProvider;
        private int _sampleRate;
        private WaveInCapabilities _deviceInfo; // Changed from _device to avoid confusion/nullability issues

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
        WaveFormat waveFormat;

        // 复用缓冲区
        private float[]? _reusableBuffer;

        /// <summary>
        /// 初始化 DirectSound 类的新实例。
        /// </summary>
        /// <param name="deviceName">输入设备名称。</param>
        /// <param name="sampleRate">采样率。</param>
        public DirectSound(string deviceName, int sampleRate = 48000)
        {
            _sampleRate = sampleRate;
            waveFormat = new WaveFormat(_sampleRate, 16, 2);

            if (string.IsNullOrEmpty(deviceName))
            {
                _deviceInfo = WaveInEvent.GetCapabilities(0); // 获取默认设备
            }
            else
            {
                var caps = GetWaveInDeviceByName(deviceName);
                if (caps == null)
                {
                    // Fallback to default or throw
                    // 为了安全，如果找不到则抛出异常，或者默认为0。这里抛出更合理，但为了稳健性，默认0也可以。
                    // 保持原逻辑抛出异常
                    throw new Exception("未找到指定的音频设备");
                }
                _deviceInfo = caps.Value;
            }

            // 初始化 WaveIn 捕获
            _waveIn = new WaveInEvent
            {
                DeviceNumber = GetDeviceNumberByName(deviceName),
                WaveFormat = waveFormat
            };
            _waveIn.DataAvailable += OnDataAvailable;

            // 初始化缓冲区
            _waveProvider = new BufferedWaveProvider(waveFormat)
            {
                DiscardOnBufferOverflow = true
            };

            // 初始化 DirectSound 输出
            _directSoundOut = new DirectSoundOut();
            _directSoundOut.Init(_waveProvider);
        }

        /// <summary>
        /// 音频数据可用时的回调。
        /// </summary>
        private void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            byte[] buffer = e.Buffer;
            int bytesRecorded = e.BytesRecorded;
            int bitsPerSample = waveFormat.BitsPerSample;

            // 计算所需样本数
            int bytesPerFrame = bitsPerSample / 8;
            int samplesNeeded = bytesRecorded / bytesPerFrame; // 假设单声道/立体声直接映射到 float 数组长度

            // 确保复用缓冲区
            if (_reusableBuffer == null || _reusableBuffer.Length < samplesNeeded)
            {
                int newSize = Math.Max(samplesNeeded, _reusableBuffer?.Length * 2 ?? samplesNeeded);
                if (newSize < 4096) newSize = 4096;
                _reusableBuffer = new float[newSize];
            }

            int samplesRead = 0;

            // 根据 bitsPerSample 进行转换
            if (bitsPerSample == 16)
            {
                // 16-bit PCM -> Float
                int sampleCount = bytesRecorded / 2;
                for (int i = 0; i < sampleCount; i++)
                {
                    short value = BitConverter.ToInt16(buffer, i * 2);
                    _reusableBuffer[i] = value / 32768f;
                }
                samplesRead = sampleCount;
            }
            else if (bitsPerSample == 32)
            {
                // 32-bit Float -> Float
                int sampleCount = bytesRecorded / 4;
                for (int i = 0; i < sampleCount; i++)
                {
                    float value = BitConverter.ToSingle(buffer, i * 4);
                    if (float.IsNaN(value))
                    {
                        value = 0.0f; // 处理 NaN 值
                    }
                    _reusableBuffer[i] = value;
                }
                samplesRead = sampleCount;
            }
            else
            {
                // 目前不支持其他格式，静默忽略或抛出（回调中抛出可能导致崩溃，建议记录日志）
                // 暂不处理
                return;
            }

            // 触发回调
            if (onDataRecevice != null)
            {
                onDataRecevice(_reusableBuffer, samplesRead);
            }
        }

        /// <summary>
        /// 获取 DirectSoundOut 对象。
        /// </summary>
        public DirectSoundOut directSoundOut
        {
            get { return _directSoundOut; }
        }

        /// <summary>
        /// 停止录制和播放。
        /// </summary>
        public void Stop()
        {
            _waveIn.StopRecording();
            _directSoundOut.Stop();
        }

        /// <summary>
        /// 开始录制和播放。
        /// </summary>
        public void Play()
        {
            _waveIn.StartRecording();
            _directSoundOut.Play();
        }

        /// <summary>
        /// 获取所有 DirectSound 设备名称。
        /// </summary>
        public static string[] GetAllDirectSoundDevices()
        {
            try
            {
                var deviceCount = WaveInEvent.DeviceCount;
                var devices = new List<string>();
                for (int i = 0; i < deviceCount; i++)
                {
                    var deviceInfo = WaveInEvent.GetCapabilities(i);
                    devices.Add(deviceInfo.ProductName);
                }
                return devices.ToArray();
            }
            catch (Exception)
            {
                throw;
            }
        }

        /// <summary>
        /// 根据名称获取输入设备信息。
        /// </summary>
        public WaveInCapabilities? GetWaveInDeviceByName(string deviceName)
        {
            try
            {
                var deviceCount = WaveInEvent.DeviceCount;
                for (int i = 0; i < deviceCount; i++)
                {
                    var deviceInfo = WaveInEvent.GetCapabilities(i);
                    if (deviceInfo.ProductName == deviceName)
                    {
                        return deviceInfo;
                    }
                }
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 根据名称获取设备编号。
        /// </summary>
        private int GetDeviceNumberByName(string deviceName)
        {
            var deviceCount = WaveInEvent.DeviceCount;
            for (int i = 0; i < deviceCount; i++)
            {
                var deviceInfo = WaveInEvent.GetCapabilities(i);
                if (deviceInfo.ProductName == deviceName)
                {
                    return i;
                }
            }
            return 0; // 默认设备
        }
    }
}
