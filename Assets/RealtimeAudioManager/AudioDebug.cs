using UnityEngine;
using AudioManager;
using System;
using UnityEngine.Audio;

namespace AudioManager    // ← 平级，不进 .Debug 子 ns
{
    [RequireComponent(typeof(AudioSource))]
    public class FFTDebugger : MonoBehaviour
    {
        #region Inspector
        [Header("FFT")]
        public int sampleRate = 48000;
        public int fftSize = 4096;
        public FFT.FillDataType fillMode = FFT.FillDataType.SILDINGWINDOW;
        public bool addWindow = true;
        public bool is20xLog10 = true;
        public AudioMixerGroup? m_AudioMixerGroup;

        [Header("信号源")]
        public bool useMicrophone = false;
        public float testFreq1 = 1000f;
        public float testFreq2 = 100f;
        public float testLevel = 0.5f;
        public bool addPinkNoise = true;
        public float pinkLevel = 0.05f;

        [Header("显示")]
        public bool showMetering = true;
        public bool showWaveform = true;
        public bool showSpectrum = true;
        public bool showPhase = false;
        #endregion

        #region 内部
        private FFT? _fft;
        
        ASIO _asio;
        private AudioSource? _src;
        private double _phase1, _phase2;

        private class Frame { public float[] data = Array.Empty<float>(); public int valid; }
        private Frame _frameA = new(), _frameB = new();
        private Frame? _writeBuf, _readBuf;
        private volatile int _hasNew;

        private float[]? _pink;
        private int _pinkIdx;
        private readonly System.Random _rand = new();

        private string? _activeMic;
        private int _micSel;

        // GUI
        private readonly Color _colL = new Color(1f, 0.8f, 0.2f);
        private readonly Color _colR = new Color(0.2f, 0.8f, 1f);
        private static readonly Color C_Green  = new Color(0.2f, 0.8f, 0.2f, 0.8f);
        private static readonly Color C_Yellow = new Color(0.9f, 0.8f, 0.1f, 0.8f);
        private static readonly Color C_Orange = new Color(1f, 0.55f, 0f, 0.8f);
        private static readonly Color C_Red    = new Color(0.95f, 0.15f, 0.15f, 0.9f);
        #endregion

        #region 生命周期
        private void Awake()
        {
            RebuildFFT();
            InitAudio();
            int maxLen = sampleRate * 2;
            _frameA.data = new float[maxLen];
            _frameB.data = new float[maxLen];
            _writeBuf = _frameA;
            _readBuf = _frameB;
            _hasNew = 0;
            GenPink();
        }

        private void InitAudio()
        {


            _asio = new ASIO("Mackie ASIO Driver",sampleRate);
            // _src = GetComponent<AudioSource>();
            // _src.loop = true;
            // _src.playOnAwake = false;
            // _src.outputAudioMixerGroup = m_AudioMixerGroup;   // 你这份里 null→设→null→设，合并成这一行
            _asio.GetAllInputChannel();
            int channelIndex = Array.IndexOf(_asio.GetAllInputChannel(), "IN 9");
            _asio.Stop();
            _asio.Play(channelIndex);
            useMicrophone = true;
        //     if (useMicrophone)
        //     {
        //         var devs = Microphone.devices;
        //         if (devs.Length == 0)
        //         {
        //             Debug.LogWarning("[FFTDebugger] 无麦克风，回退测试信号");
        //             useMicrophone = false;
        //             goto TestSignal;
        //         }

        //         string devName = (_micSel <= 0 || _micSel > devs.Length) ? null : devs[_micSel - 1];
        //         _activeMic = devName;

        //         int trySR = sampleRate;
        //         AudioClip? micClip = Microphone.Start(devName, true, 1, trySR);
        //         if (micClip == null)
        //         {
        //             trySR = 48000;
        //             Microphone.End(devName);
        //             micClip = Microphone.Start(devName, true, 1, trySR);
        //         }
        //         if (micClip == null)
        //         {
        //             Debug.LogError($"[FFTDebugger] Microphone.Start 失败，设备={(devName ?? "default")}");
        //             useMicrophone = false;
        //             goto TestSignal;
        //         }
        //         if (micClip.frequency != sampleRate)
        //             Debug.Log($"[FFTDebugger] 麦克风实际 SR={micClip.frequency}（请求 {sampleRate}），FFT 系数按 {sampleRate} 算");

        //         _src.clip = micClip;
        //         _src.loop = true;
        //         _src.Play();
        //         Debug.Log($"[FFTDebugger] 麦克风启动: {(devName ?? "default")}, SR={micClip.frequency}");
        //         return;
        //     }

        // TestSignal:
        //     _src.clip = AudioClip.Create("FFTDebug", sampleRate * 2, 2, sampleRate, false);
        //     _src.Play();
        }

        private void RebuildFFT()
        {
            _fft = new FFT(sampleRate);
            _fft.zeroPadSize = fftSize;
            _fft.slidingWindowSize = fftSize;
            _fft.fillDataType = fillMode;
            _fft.windowType = WindowType.FlattopWindow;
            _fft.is20xLog10 = is20xLog10;
        }

        private void GenPink()
        {
            const int N = 1 << 16;
            _pink = new float[N];
            float[] b = new float[7];
            for (int i = 0; i < N; i++)
            {
                int r = i;
                for (int s = 0, mask = 1; s < 7; s++, mask <<= 1)
                    if ((r & mask) != 0) b[s] = UnityEngine.Random.Range(-1f, 1f);
                float sum = 0; for (int s = 0; s < 7; s++) sum += b[s];
                _pink[i] = sum * (1f / 7f) * pinkLevel;
            }
            _pinkIdx = 0;
        }

        private void Update()
        {
            // if (_hasNew != 0 && _readBuf != null && _fft != null)
            // {
            //     try { _fft.OnDataRecevice(_readBuf.data, _readBuf.valid); } catch (Exception e) { Debug.LogException(e); }
            //     _hasNew = 0;
            // }
            if (_asio != null)
            {   //不会卡线程 异步获取数据 不连续在FFT之前
                _fft.OnDataRecevice(_asio.InputBuffer);
            }
        }

        private void OnDestroy()
        {
            // if (useMicrophone && _activeMic != null)
            //     Microphone.End(_activeMic);
        }
        #endregion

        #region 音频线程
        private void OnAudioFilterRead(float[] data, int channels)
        {
            int len = data.Length;
            if (useMicrophone)
            {
                // mic data 已在 data 里，啥也别盖
            }
            else
            {
                double sr = sampleRate;
                double inc1 = 2.0 * Math.PI * testFreq1 / sr;
                double inc2 = 2.0 * Math.PI * testFreq2 / sr;
                var pink = _pink;
                int pi = _pinkIdx;
                for (int i = 0; i < len; i += 2)
                {
                    float s1 = (float)(testLevel * Math.Sin(_phase1));
                    float s2 = (float)(testLevel * Math.Sin(_phase2));
                    float n = 0;
                    if (addPinkNoise && pink != null)
                    {
                        n = pink[pi];
                        pi = (pi + 1) & (pink.Length - 1);
                    }
                    data[i] = s1 + n;
                    data[i + 1] = s2 + n;
                    _phase1 += inc1; _phase2 += inc2;
                }
                _phase1 %= 2.0 * Math.PI;
                _phase2 %= 2.0 * Math.PI;
                _pinkIdx = pi;
            }

            var wb = _writeBuf;
            if (wb != null && wb.data.Length >= len)
            {
                Array.Copy(data, wb.data, len);
                wb.valid = len;
                _readBuf = wb;
                _writeBuf = (_writeBuf == _frameA) ? _frameB : _frameA;
                _hasNew = 1;
            }
        }
        #endregion

        #region 电平表（修裁字：label 画表内顶，不往 rc.y-14 飘）
        private static void DrawMeterV(Rect rc, float dbVal, float lo = -60f, float hi = 0f, string? label = null)
        {
            GUI.Box(rc, "");
            float t = Mathf.InverseLerp(lo, hi, dbVal);

            // 色带 -3/ -9/ -18
            float[] brk = { 0f, -3f, -9f, -18f, lo };
            Color[] col = { C_Red, C_Orange, C_Yellow, C_Green };
            for (int s = 0; s < col.Length; s++)
            {
                float t0 = Mathf.InverseLerp(lo, hi, brk[s + 1]);
                float t1 = Mathf.InverseLerp(lo, hi, brk[s]);
                float y0 = rc.y + rc.height - t0 * rc.height;
                float y1 = rc.y + rc.height - t1 * rc.height;
                GUI.color = col[s];
                GUI.DrawTexture(new Rect(rc.x, y1, rc.width, y0 - y1), Texture2D.whiteTexture);
            }

            // 指针
            float py = rc.y + rc.height - t * rc.height;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(rc.x, py - 0.5f, rc.width, 1), Texture2D.whiteTexture);

            // 刻度（-60/-36/-18/-9/-3/0），标值在表右侧
            GUI.color = new Color(1, 1, 1, 0.5f);
            foreach (var mk in new[] { 0, -3, -9, -18, -36, -60 })
            {
                float my = rc.y + rc.height - Mathf.InverseLerp(lo, hi, mk) * rc.height;
                GUI.DrawTexture(new Rect(rc.x, my - 0.5f, 3, 1), Texture2D.whiteTexture);
                if (mk >= -18)
                    GUI.Label(new Rect(rc.x + rc.width + 2, my - 6, 30, 24), $"{mk}");
            }

            // label → 画【表内顶部】，不往 rc.y-14 飘（避免被父 BOX 裁）
            if (!string.IsNullOrEmpty(label))
            {
                GUI.color = Color.white;
                GUI.Label(new Rect(rc.x, rc.y + 2, rc.width + 40, 24), label);
            }
            GUI.color = Color.white;
        }

        private static void DrawLUFSMeter(Rect rc, float lufs, string label)
        {
            GUI.Box(rc, "");
            const float lo = -40f, hi = 5f;
            float t = Mathf.InverseLerp(lo, hi, lufs);

            float[] brk = { hi, -12f, -24f, lo };
            Color[] col = { C_Red, C_Orange, C_Green };
            for (int s = 0; s < col.Length; s++)
            {
                float t0 = Mathf.InverseLerp(lo, hi, brk[s + 1]);
                float t1 = Mathf.InverseLerp(lo, hi, brk[s]);
                float y0 = rc.y + rc.height - t0 * rc.height;
                float y1 = rc.y + rc.height - t1 * rc.height;
                GUI.color = col[s];
                GUI.DrawTexture(new Rect(rc.x, y1, rc.width, y0 - y1), Texture2D.whiteTexture);
            }
            float py = rc.y + rc.height - t * rc.height;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(rc.x, py - 0.5f, rc.width, 1), Texture2D.whiteTexture);

            // 刻度
            GUI.color = new Color(1, 1, 1, 0.4f);
            foreach (var mk in new[] { 0, -12, -24, -40 })
            {
                float my = rc.y + rc.height - Mathf.InverseLerp(lo, hi, mk) * rc.height;
                GUI.DrawTexture(new Rect(rc.x, my - 0.5f, 3, 1), Texture2D.whiteTexture);
                GUI.Label(new Rect(rc.x + rc.width + 2, my - 6, 30, 24), $"{mk}");
            }

            // label 画表内顶，不 rc.y-14
            GUI.color = Color.white;
            GUI.Label(new Rect(rc.x, rc.y + 2, rc.width, 24), $"{label}: {lufs:F1}");
            GUI.color = Color.white;
        }
        #endregion

        #region OnGUI（1080p grid：左栏窄=控制+表，右栏宽=波形/频谱/相位）
        public int stepY = 18;

        private void OnGUI()
        {
            if (_fft == null) return;
            var sd = _fft.spectrumData;
            int pad = 10;

            // ========== 左栏（窄，480 宽）= 控制栏 + 电平表 + 文本面板 ==========
            int leftW = 470;  // 左栏总宽
            int yL = pad;

            // --- 控制栏 ---
            int ctrlRows = useMicrophone ? 6 : 5;
            int ctrlH = ctrlRows * stepY + 24;
            GUI.Box(new Rect(pad, yL, leftW, ctrlH), "");
            GUI.Label(new Rect(pad + 4, yL + 2, leftW - 8, stepY), "=== FFT Debug (BS.1770-4 / EBU R128) ===");
            yL += stepY;

            if (GUI.Button(new Rect(pad + 4, yL, 80, stepY), "Reset LUFS")) RebuildFFT();
            yL += stepY;

            // Mic toggle + 设备下拉（Popup 比 Toolbar 更适合设备列表）
            bool newMic = GUI.Toggle(new Rect(pad + 4, yL, 100, stepY), useMicrophone, "Mic Input");
            if (newMic != useMicrophone)
            {
                useMicrophone = newMic;
                if (_src != null) { _src.Stop(); if (_activeMic != null) Microphone.End(_activeMic); }
                _activeMic = null; _micSel = 0;
                InitAudio();
            }

            // var devs = Microphone.devices;
            // int total = devs.Length + 1; // +1 for "(default)"
            // string[] items = new string[total];
            // items[0] = "(default)";
            // for (int i = 0; i < devs.Length; i++)
            // {
            //     // 设备名可能很长（Realtek / "Microphone (Built-in)"），截断免 Toolbar 撑爆
            //     string d = devs[i];
            //     items[i + 1] = d.Length > 30 ? d.Substring(0, 30) : d;
            // }

            // // 左栏宽 leftW=470，toggle 占 108，剩 ~358 给设备条
            // int devAreaW = leftW - 108 - 8;

            // if (total <= 8)
            // {
            //     // 一行 Toolbar（绝大多数情况）
            //     int newSel = GUI.Toolbar(new Rect(pad + 108, yL, devAreaW, stepY), _micSel, items);
            //     if (newSel != _micSel)
            //     {
            //         _micSel = newSel;
            //         if (useMicrophone)
            //         {
            //             if (_src != null) { _src.Stop(); if (_activeMic != null) Microphone.End(_activeMic); }
            //             InitAudio();
            //         }
            //     }
            // }
            // else
            // {
            //     // 设备多（虚拟麦一堆）→ 2 行 SelectionGrid 4 列
            //     int newSel = GUI.SelectionGrid(new Rect(pad + 108, yL, devAreaW, stepY * 8), _micSel, items, 4);
            //     if (newSel != _micSel)
            //     {
            //         _micSel = newSel;
            //         if (useMicrophone)
            //         {
            //             if (_src != null) { _src.Stop(); if (_activeMic != null) Microphone.End(_activeMic); }
            //             InitAudio();
            //         }
            //     }
            //     yL += stepY; // SelectionGrid 2 行，多占一行
            // }
            // yL += stepY;

            // SR
            GUI.Label(new Rect(pad + 4, yL, 60, stepY), "SR:");
            if (int.TryParse(GUI.TextField(new Rect(pad + 44, yL, 60, stepY), sampleRate.ToString()), out int nsr) && nsr != sampleRate)
            {
                sampleRate = nsr;
                RebuildFFT();
                if (_src != null) { _src.Stop(); if (useMicrophone && _activeMic != null) Microphone.End(_activeMic); InitAudio(); }
                GenPink();
            }
            yL += stepY;

            // FFT Size
            GUI.Label(new Rect(pad + 4, yL, 60, stepY), "FFT:");
            if (GUI.Button(new Rect(pad + 44, yL, 60, stepY), fftSize.ToString()))
            {
                int[] sz = { 1024, 2048, 4096, 8192, 16384 };
                fftSize = sz[(System.Array.IndexOf(sz, fftSize) + 1) % sz.Length];
                if (_fft != null) { _fft.zeroPadSize = fftSize; _fft.slidingWindowSize = fftSize; }
            }
            yL += stepY;

            is20xLog10 = GUI.Toggle(new Rect(pad + 4, yL, 100, stepY), is20xLog10, "Spectrum dB");
            if (_fft != null) _fft.is20xLog10 = is20xLog10;
            yL += stepY + 4;

            // --- 左栏：电平表（控制栏正下方，高度给够 300，不裁）---
            int meterTop = yL;
            int meterW = 28;
            int meterH = 300;   // ↑ 从 260→300，LUFS 三组 + Peak/RMS/TP 六表不顶
            int meterGap = 6;

            // --- 右半屏锚（从 pad+leftW+10 起，1080p 约 1420px 宽可用）---
            int rightX = pad + leftW +100;   // ≈ 490
            int rightW = 1920 - rightX - pad; // ≈ 1420，给波形/频谱 700 绰绰有余

            if (showMetering)
            {
                var ml = sd.meteringLeft;
                var mr = sd.meteringRight;

                // === 左栏：竖表 L(Peak/RMS/TP) + 分隔 + R(Peak/RMS/TP) ===
                int mx = pad;
                DrawMeterV(new Rect(mx, meterTop, meterW, meterH), ml.peakDB, -60, 0, "L Peak"); mx += meterW + meterGap;
                DrawMeterV(new Rect(mx, meterTop, meterW, meterH), ml.rmsDB, -60, 0, "L RMS"); mx += meterW + meterGap;
                DrawMeterV(new Rect(mx, meterTop, meterW, meterH), ml.truePeakDB, -60, 0, "L TP"); mx += meterW + meterGap + 10;
                DrawMeterV(new Rect(mx, meterTop, meterW, meterH), mr.peakDB, -60, 0, "R Peak"); mx += meterW + meterGap;
                DrawMeterV(new Rect(mx, meterTop, meterW, meterH), mr.rmsDB, -60, 0, "R RMS"); mx += meterW + meterGap;
                DrawMeterV(new Rect(mx, meterTop, meterW, meterH), mr.truePeakDB, -60, 0, "R TP"); mx += meterW + meterGap + 14;

                // LUFS 宽表（紧跟竖表右）
                int lufsW = meterW;
                int ly = meterTop;
                DrawLUFSMeter(new Rect(mx, ly, lufsW, meterH / 3 - 4), ml.lufsBlock, "Block L"); ly += meterH / 3 + 2;
                DrawLUFSMeter(new Rect(mx, ly, lufsW, meterH / 3 - 4), ml.lufsMomentary, "Mom L"); ly += meterH / 3 + 2;
                DrawLUFSMeter(new Rect(mx, ly, lufsW, meterH / 3 - 4), ml.lufsIntegrated, "Int L");

                mx += lufsW + 14; ly = meterTop;
                DrawLUFSMeter(new Rect(mx, ly, lufsW, meterH / 3 - 4), mr.lufsBlock, "Block R"); ly += meterH / 3 + 2;
                DrawLUFSMeter(new Rect(mx, ly, lufsW, meterH / 3 - 4), mr.lufsMomentary, "Mom R"); ly += meterH / 3 + 2;
                DrawLUFSMeter(new Rect(mx, ly, lufsW, meterH / 3 - 4), mr.lufsIntegrated, "Int R");

                // === 文本面板：挪到左栏 meterTop 右侧、rightX 左侧的剩余缝里，或干脆放右栏顶 ===
                // 这里放右栏顶（rightX, pad），横向 700 以内，不挤左栏
            }

            // 左栏 y 流：控制栏 + 表 之后，下面还可以塞点别的，但波形/频谱挪右栏了，左栏到表就停
            // yL = meterTop + meterH + 6; // 左栏如果还要往下加东西用这个

            // ========== 右栏（宽，rightX 起）= 文本面板 + 波形 + 频谱 + 相位 ==========
            int yR = pad;  // 右栏从顶起，跟左栏控制栏顶对齐

            // --- 文本面板（右栏顶，替代原来左侧 rx,ry 那块）---
            if (showMetering)
            {
                var ml = sd.meteringLeft;
                var mr = sd.meteringRight;
                int tx = rightX, ty = yR+30;
                int txtW = 500;
                GUI.Box(new Rect(tx, ty, txtW, 4 * stepY + 8), "Metering Text");
                ty += 2;
                GUI.Label(new Rect(tx + 4, ty, txtW - 8, stepY), $"L: RMS={ml.rms:F4}({ml.rmsDB:F1})  Peak={ml.peak:F4}({ml.peakDB:F1})  TP={ml.truePeak:F4}({ml.truePeakDB:F1})");
                ty += stepY;
                GUI.Label(new Rect(tx + 4, ty, txtW - 8, stepY), $"R: RMS={mr.rms:F4}({mr.rmsDB:F1})  Peak={mr.peak:F4}({mr.peakDB:F1})  TP={mr.truePeak:F4}({mr.truePeakDB:F1})");
                ty += stepY;
                GUI.Label(new Rect(tx + 4, ty, txtW - 8, stepY), $"LUFS L: Block={ml.lufsBlock:F2}  Mom={ml.lufsMomentary:F2}  Int={ml.lufsIntegrated:F2}");
                ty += stepY;
                GUI.Label(new Rect(tx + 4, ty, txtW - 8, stepY), $"LUFS R: Block={mr.lufsBlock:F2}  Mom={mr.lufsMomentary:F2}  Int={mr.lufsIntegrated:F2}");
                yR = ty + stepY + 6; // 右栏 y 从文本面板底继续
            }

            // --- 时域波形（右栏）---
            if (showWaveform && sd.windowBuffer != null)
            {
                int ww = Mathf.Min(700, rightW - 20);
                int wh = 140;
                GUI.Box(new Rect(rightX, yR, ww, wh), "Waveform (interleaved)");
                var wb = sd.windowBuffer;
                int n = wb.Length / 2;
                Rect r = new Rect(rightX + 40, yR + 16, ww - 50, wh - 26);
                GUI.Box(r, "");
                float cx = r.y + r.height / 2;
                if (n > 1)
                {
                    float dx = r.width / (n - 1);
                    GUI.color = new Color(_colL.r, _colL.g, _colL.b, 0.7f);
                    for (int i = 0; i < n - 1; i++)
                        DrawLine(r.x + i * dx, cx - wb[i * 2] * (wh * 0.4f),
                                 r.x + (i + 1) * dx, cx - wb[(i + 1) * 2] * (wh * 0.4f), _colL, 1);
                    GUI.color = new Color(_colR.r, _colR.g, _colR.b, 0.7f);
                    for (int i = 0; i < n - 1; i++)
                        DrawLine(r.x + i * dx, cx - wb[i * 2 + 1] * (wh * 0.4f),
                                 r.x + (i + 1) * dx, cx - wb[(i + 1) * 2 + 1] * (wh * 0.4f), _colR, 1);
                }
                GUI.color = Color.white;
                yR += wh + 6;
            }

            // --- 频谱条（右栏）---
            // 把原来的频谱绘制部分全换成这个，其他代码一个字别动
if (showSpectrum && sd.amplitudesLeft != null)
{
    int sw = Mathf.Min(700, rightW - 20);
    int sh = 260;
    Rect spectrumRect = new Rect(rightX, yR, sw, sh);
    Rect srct = new Rect(rightX + 40, yR + 16, sw - 50, sh - 26);
    var aL = sd.amplitudesLeft;
    var aR = sd.amplitudesRight;
    int N = aL.Length;
    // ✅ 第一步：先画红色背景，验证Rect是不是在屏幕上（这行如果看不见，说明坐标错了）
    // GUI.color = Color.red;
    // GUI.DrawTexture(spectrumRect, Texture2D.whiteTexture);
    GUI.color = Color.white;

    // ✅ 验证坐标：立刻看控制台，y值如果大于Screen.height，说明跑到屏幕外面了
    Debug.Log($"频谱坐标：x={srct.x}, y={srct.y}, 宽={srct.width}, 高={srct.height}，屏幕高={Screen.height}");
    if (srct.y > Screen.height)
    {
        Debug.LogError("❌ Rect跑到屏幕外面了！把yR改小：yR = Screen.height - sh - 50;");
        yR = Screen.height - sh - 50; // 强制拉回屏幕内
        srct.y = yR + 16;
    }

    // ✅ 第二步：强行放大maxA，哪怕数值不准，先让条出来
    float maxA = 1e-12f;
    for (int i = 0; i < N; i++)
    {
        if (float.IsNaN(aL[i]) || float.IsNaN(aR[i])) continue;
        if (aL[i] > maxA) maxA = aL[i];
        if (aR[i] > maxA) maxA = aR[i];
    }
    maxA = Mathf.Max(maxA, 1e-3f); // 强行放大1000倍，肯定能看见
    Debug.Log($"强制maxA={maxA:F6}");

    float barW = srct.width / (float)N;
    for (int i = 0; i < N; i++)
    {
        float hl = (aL[i] / maxA) * srct.height * 0.8f;
        float hr = (aR[i] / maxA) * srct.height * 0.8f;
        hl = Mathf.Max(hl, 2f); // 最小2像素，不可能看不见
        hr = Mathf.Max(hr, 2f);

        float bx = srct.x + i * barW;
        // ✅ 用Label画，比DrawTexture稳10倍，不用依赖Texture
        GUI.color = Color.yellow; // 左声道黄条
        GUI.Label(new Rect(bx, srct.y + srct.height - hl, barW * 0.4f, hl), GUIContent.none);
        GUI.color = Color.cyan;   // 右声道青条
        GUI.Label(new Rect(bx + barW * 0.45f, srct.y + srct.height - hr, barW * 0.4f, hr), GUIContent.none);
    }
    GUI.color = Color.white;
    yR += sh + 6;
}

            // --- 相位（右栏）---
            if (showPhase && sd.phasesLeft != null)
            {
                int pw = Mathf.Min(700, rightW - 20);
                int ph = 100;
                GUI.Box(new Rect(rightX, yR, pw, ph), "Unwrapped Phase (rad)");
                var pL = sd.phasesLeft; var pR = sd.phasesRight;
                int N = pL.Length;
                Rect pr = new Rect(rightX + 40, yR + 16, pw - 50, ph - 26);
                GUI.Box(pr, "");
                float cy = pr.y + pr.height / 2;
                float dx = pr.width / (float)(N - 1);
                float scale = pr.height / (2f * Mathf.PI);
                GUI.color = _colL;
                for (int i = 0; i < N - 1; i++)
                    DrawLine(pr.x + i * dx, cy - pL[i] * scale, pr.x + (i + 1) * dx, cy - pL[i + 1] * scale, _colL, 1);
                GUI.color = _colR;
                for (int i = 0; i < N - 1; i++)
                    DrawLine(pr.x + i * dx, cy - pR[i] * scale, pr.x + (i + 1) * dx, cy - pR[i + 1] * scale, _colR, 1);
                GUI.color = Color.white;
            }
        }

        #if UNITY_EDITOR
        private static void DrawLine(float x0, float y0, float x1, float y1, Color c, float thick)
        {
            UnityEditor.Handles.color = c;
            UnityEditor.Handles.DrawLine(new Vector2(x0, y0), new Vector2(x1, y1));
            UnityEditor.Handles.color = Color.white;
        }
        #else
        private static void DrawLine(float x0, float y0, float x1, float y1, Color c, float thick) { }
        #endif
        #endregion
    }
}