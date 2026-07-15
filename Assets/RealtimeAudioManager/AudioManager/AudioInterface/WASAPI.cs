using NAudio.CoreAudioApi;
using NAudio.Wave;
using System;
using System.Linq;

namespace AudioManager
{
    /// <summary>
    /// 处理 WASAPI 音频捕获（强制 Float32，与 ASIO 归一化完全一致）
    /// 输出严格遵循 LRLR 交错 float[] 契约，与 ASIO/DirectSound 接口一致
    /// </summary>
    public class WASAPI : IDisposable
    {
        private WasapiCapture? _wasapiCapture;
        private MMDevice? _device;
        private readonly int _sampleRate;
        private readonly object _bufferLock = new();

        /// <summary>
        /// 统一回调契约：LRLR 交错 float[]，validLength = 采样点数 × 2
        /// 数据已归一化到 [-1.0, 1.0]，与 ASIO 完全一致
        /// </summary>
        public delegate void OnDataRecevice(float[] buffer, int validLength);
        public OnDataRecevice? onDataRecevice;

        // 零 GC 复用缓冲区（仅存 L/R 双通道数据）
        private float[]? _reusableBuffer;

        /// <summary>
        /// 初始化 WASAPI 采集（强制 32-bit Float，双通道）
        /// </summary>
        /// <param name="deviceName">设备名，空=默认输入设备</param>
        /// <param name="sampleRate">采样率（驱动可能拒绝不支持的采样率）</param>
        /// <param name="useLoopback">true=捕获系统声音（Loopback），false=捕获麦克风/输入设备</param>
        public WASAPI(string deviceName = "", int sampleRate = 48000, bool useLoopback = false)
        {
            _sampleRate = sampleRate;
            var enumerator = new MMDeviceEnumerator();
            
            // Loopback 用 Render 设备，否则用 Capture 设备
            DataFlow flow = useLoopback ? DataFlow.Render : DataFlow.Capture;
            
            if (string.IsNullOrEmpty(deviceName))
            {
                _device = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            }
            else
            {
                _device = GetMMDeviceByName(deviceName, flow)
                          ?? enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            }

            // 强制使用 32-bit Float，双通道
            var waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(_sampleRate, 2);
            
            _wasapiCapture = new WasapiCapture(_device, false, 100);
            _wasapiCapture.WaveFormat = waveFormat;
            _wasapiCapture.DataAvailable += OnDataAvailable;
            
            // Loopback 模式需要设置标志
            if (useLoopback)
            {
                // 通过反射设置内部标志（NAudio 2.0 没有直接暴露）
                var flagsField = typeof(WasapiCapture).GetField(
                    "audioClientStreamFlags", 
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (flagsField != null)
                {
                    var currentFlags = (AudioClientStreamFlags)(flagsField.GetValue(_wasapiCapture) ?? 0);
                    flagsField.SetValue(_wasapiCapture, currentFlags | AudioClientStreamFlags.Loopback);
                }
            }
        }

        /// <summary>
        /// 核心回调：WASAPI 数据到达（已在驱动层转为 Float32）
        /// </summary>
        private void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            if (e.BytesRecorded == 0) return;
            
            // WASAPI 已强制为 32-bit Float，4字节每样本
            int floatCount = e.BytesRecorded / 4;
            
            lock (_bufferLock)
            {
                // 确保缓冲区足够大（LRLR 交错，长度为 floatCount）
                if (_reusableBuffer == null || _reusableBuffer.Length < floatCount)
                {
                    // 扩容策略：至少 4096，且为 2 的幂（FFT 友好）
                    int newSize = floatCount;
                    if (newSize < 4096) newSize = 4096;
                    newSize = NextPowerOfTwo(newSize);
                    _reusableBuffer = new float[newSize];
                }
                
                // 零拷贝：直接复制 float 数据（WASAPI 已归一化到 [-1,1]）
                Buffer.BlockCopy(e.Buffer, 0, _reusableBuffer, 0, e.BytesRecorded);
                
                // 回调：数据始终是 LRLR 交错，长度为 floatCount
                onDataRecevice?.Invoke(_reusableBuffer, floatCount);
            }
        }

        /// <summary>
        /// 开始采集
        /// </summary>
        public void Start() => _wasapiCapture?.StartRecording();

        /// <summary>
        /// 停止采集
        /// </summary>
        public void Stop()
        {
            if (_wasapiCapture?.CaptureState == CaptureState.Capturing)
            {
                _wasapiCapture.StopRecording();
            }
        }

        /// <summary>
        /// 获取实际采样率（驱动可能调整）
        /// </summary>
        public int ActualSampleRate => _wasapiCapture?.WaveFormat.SampleRate ?? _sampleRate;

        /// <summary>
        /// 获取通道数（应为 2）
        /// </summary>
        public int ChannelCount => _wasapiCapture?.WaveFormat.Channels ?? 2;

        /// <summary>
        /// 获取所有输入设备（Capture）
        /// </summary>
        public static string[] GetAllInputDevices() =>
            new MMDeviceEnumerator()
                .EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
                .Select(d => d.FriendlyName)
                .ToArray();

        /// <summary>
        /// 获取所有输出设备（Render，用于 Loopback）
        /// </summary>
        public static string[] GetAllOutputDevices() =>
            new MMDeviceEnumerator()
                .EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
                .Select(d => d.FriendlyName)
                .ToArray();

        /// <summary>
        /// 获取所有活动设备（按类型）
        /// </summary>
        public static string[] GetAllDevices(DataFlow flow) =>
            new MMDeviceEnumerator()
                .EnumerateAudioEndPoints(flow, DeviceState.Active)
                .Select(d => d.FriendlyName)
                .ToArray();

        private static MMDevice? GetMMDeviceByName(string name, DataFlow flow)
        {
            foreach (var dev in new MMDeviceEnumerator().EnumerateAudioEndPoints(flow, DeviceState.Active))
                if (dev.FriendlyName.Contains(name, StringComparison.OrdinalIgnoreCase))
                    return dev;
            return null;
        }

        /// <summary>
        /// 计算大于等于给定值的最小 2 的幂（FFT 友好）
        /// </summary>
        private static int NextPowerOfTwo(int value)
        {
            value--;
            value |= value >> 1;
            value |= value >> 2;
            value |= value >> 4;
            value |= value >> 8;
            value |= value >> 16;
            return value + 1;
        }

        /// <summary>
        /// 释放资源（必须调用）
        /// </summary>
        public void Dispose()
        {
            Stop();
            
            // 注意顺序：先释放 Capture，再释放 Device
            _wasapiCapture?.Dispose();
            _wasapiCapture = null;
            
            _device?.Dispose();
            _device = null;
            
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// 获取当前设备名称
        /// </summary>
        public string? DeviceName => _device?.FriendlyName;

        /// <summary>
        /// 是否正在采集
        /// </summary>
        public bool IsCapturing => _wasapiCapture?.CaptureState == CaptureState.Capturing;

        /// <summary>
        /// 获取音频格式详情（调试用）
        /// </summary>
        public string GetFormatDetails()
        {
            if (_wasapiCapture == null) return "Not initialized";
            var fmt = _wasapiCapture.WaveFormat;
            return $"SampleRate: {fmt.SampleRate}Hz, " +
                   $"Channels: {fmt.Channels}, " +
                   $"Bits: {fmt.BitsPerSample}-bit, " +
                   $"Encoding: {fmt.Encoding}";
        }
    }
}