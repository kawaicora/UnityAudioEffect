using System;
using System.Numerics;

namespace AudioManager
{
    public class FFT
    {
        #region 公开枚举 / 数据结构
        public enum FillDataType
        {
            SILDINGWINDOW,
            ZEROPAD,
            SILDINGWINDOW_AND_ZEROPAD,
            ZEROPAD_AND_SILDINGWINDOW,
            NONE
        }

        public struct SpectrumData
        {
            public float[]? buffer;           // 原始交织输入（最近一帧）
            public float[]? windowBuffer;    // 当前 FFT 输入（交织，debug 波形）
            public float[]? frequencies;      // Hz，长度 = fftSize/2
            public float[]? amplitudesLeft;   // 幅度谱（线性或 dB 看 is20xLog10）
            public float[]? amplitudesRight;
            public float volumeLeft;          // 兼容旧代码：RMS
            public float volumeRight;
            public float[]? phasesLeft;       // 解卷绕相位
            public float[]? phasesRight;
            public MeteringData meteringLeft;
            public MeteringData meteringRight;
        }

        /// <summary>BS.1770-4 计量输出</summary>
        public struct MeteringData
        {
            public float rms;
            public float rmsDB;
            public float peak;
            public float peakDB;
            public float truePeak;       // 4× Catmull-Rom 近似（ITU BS.1770 可视化级）
            public float truePeakDB;
            public float lufsBlock;      // 单 block K-weighted
            public float lufsMomentary;  // EBU R128：400ms 窗 75% overlap
            public float lufsIntegrated; // EBU R128：双门限 gating 骨架
        }

        public SpectrumData spectrumData => _sd;
        #endregion

        #region 字段
        private SlidingWindow? _swL;
        private SlidingWindow? _swR;
        private FillDataType _fillMode = FillDataType.SILDINGWINDOW_AND_ZEROPAD;

        private int _zeroPadSize = 4096;
        private int _swSize = 4096;
        private int _sr = 48000;
        public WindowType windowType = WindowType.None;
        private bool _isLog = true;

        // FFT 复用 buffer
        private Complex[]? _fftL;
        private Complex[]? _fftR;
        private int _fftBufSize;

        // 通道分离复用
        private float[]? _chL, _chR;
        private float[]? _zL, _zR;

        private SpectrumData _sd;

        // ===== K-weighting（BS.1770-4 精确 f0/Q，bilinear）=====
        private float HS_b0, HS_b1, HS_b2, HS_a1, HS_a2; // Stage1 High Shelf
        private float HP_b0, HP_b1, HP_b2, HP_a1, HP_a2; // Stage2 High Pass (RLB)

        private struct KF
        {
            public float hx1, hx2, hy1, hy2; // Stage1 history
            public float px1, px2, py1, py2; // Stage2 history
        }
        private KF _kfL, _kfR;

        // ===== LUFS 累计 =====
        // Momentary: 400ms ring
        private float[]? _mRingL, _mRingR;
        private int _mIdxL, _mIdxR, _mLen;

        // Integrated: EBU R128 双门限 gating
        private float[]? _iG_L, _iG_R;
        private int _iCntL, _iCntR;
        private const float AbsoluteGate = -70f; // LUFS
        #endregion

        #region 构造 / 采样率
        public FFT(int sampleRate = 48000)
        {
            _sr = sampleRate;
            RecalcK(_sr);
            _sd = new SpectrumData();
        }

        public int sampleRate
        {
            get => _sr;
            set
            {
                if (_sr != value)
                {
                    _sr = value;
                    RecalcK(value);
                    _mRingL = _mRingR = null;
                    _iG_L = _iG_R = null;
                    _iCntL = _iCntR = 0;
                }
            }
        }

        public FillDataType fillDataType { set => _fillMode = value; get => _fillMode; }
        public int zeroPadSize
        {
            set
            {
                if (!FFTCore.IsPowerOfTwo(value)) throw new ArgumentException("zeroPadSize 必须是 2 的幂");
                _zeroPadSize = value;
            }
        }
        public int slidingWindowSize { set => _swSize = value; }
        public bool is20xLog10 { set => _isLog = value; }
        #endregion

        #region K-weighting 系数（BS.1770-4 精确值）
        /// <summary>
        /// Stage1: High Shelf fc≈1681.97 Hz, +4 dB, Q≈0.7071
        /// Stage2: High Pass   fc≈38.14 Hz,   Q≈0.5003 (RLB)
        /// 任意 sr bilinear 重算
        /// </summary>
        private void RecalcK(int sr)
        {
            double fs = sr, pi = Math.PI;

            // Stage1
            {
                const double f0 = 1681.974450955533;
                const double G  = 3.999843853501;
                const double Q  = 0.7071752369554196;
                double A = Math.Pow(10, G / 40.0);
                double w0 = 2 * pi * f0 / fs;
                double alpha = Math.Sin(w0) / (2 * Q);
                double c = Math.Cos(w0);

                double b0 = A * ((A + 1) + (A - 1) * c + 2 * Math.Sqrt(A) * alpha);
                double b1 = -2 * A * ((A - 1) + (A + 1) * c);
                double b2 = A * ((A + 1) + (A - 1) * c - 2 * Math.Sqrt(A) * alpha);
                double a0 = (A + 1) - (A - 1) * c + 2 * Math.Sqrt(A) * alpha;
                double a1 = 2 * ((A - 1) - (A + 1) * c);
                double a2 = (A + 1) - (A - 1) * c - 2 * Math.Sqrt(A) * alpha;

                HS_b0 = (float)(b0 / a0); HS_b1 = (float)(b1 / a0); HS_b2 = (float)(b2 / a0);
                HS_a1 = (float)(a1 / a0); HS_a2 = (float)(a2 / a0);
            }

            // Stage2 (RLB)
            {
                const double f0 = 38.13547087613982;
                const double Q  = 0.5003270373238773;
                double w0 = 2 * pi * f0 / fs;
                double alpha = Math.Sin(w0) / (2 * Q);
                double c = Math.Cos(w0);

                double b0 = (1 + c) / 2; double b1 = -(1 + c); double b2 = (1 + c) / 2;
                double a0 = 1 + alpha;     double a1 = -2 * c;  double a2 = 1 - alpha;

                HP_b0 = (float)(b0 / a0); HP_b1 = (float)(b1 / a0); HP_b2 = (float)(b2 / a0);
                HP_a1 = (float)(a1 / a0); HP_a2 = (float)(a2 / a0);
            }
        }
        #endregion

        #region 计量核心（BS.1770-4 全链路）
        /// <summary>单声道 BS.1770-4：返回 block G = mean(K-weighted y²)</summary>
        private float MeteringBlock(float[] s, ref KF kf,
                                    out float rms, out float peak, out float truePeak)
        {
            int n = s.Length;
            rms = 0; peak = 0; truePeak = 0;
            if (n == 0) { rms = 0; return 0; }

            float hs_b0=HS_b0,hs_b1=HS_b1,hs_b2=HS_b2,hs_a1=HS_a1,hs_a2=HS_a2;
            float hp_b0=HP_b0,hp_b1=HP_b1,hp_b2=HP_b2,hp_a1=HP_a1,hp_a2=HP_a2;

            float hx1=kf.hx1,hx2=kf.hx2,hy1=kf.hy1,hy2=kf.hy2;
            float px1=kf.px1,px2=kf.px2,py1=kf.py1,py2=kf.py2;

            float sumSq=0, sumLk=0;

            for (int i = 0; i < n; i++)
            {
                float v = s[i];
                float a = Math.Abs(v);

                // 1) Sample Peak
                if (a > peak) peak = a;

                // 2) RMS
                sumSq += v * v;

                // 3) TruePeak — 4pt Catmull-Rom (ITU BS.1770 近似，可视化级)
                if (i > 0 && i + 2 < n)
                {
                    float y0=s[i-1], y1=v, y2=s[i+1], y3=s[i+2];
                    float c0=y1, c1=0.5f*(y2-y0);
                    float c2=y0 - 2.5f*y1 + 2f*y2 - 0.5f*y3;
                    float c3=0.5f*(y3-y0) + 1.5f*(y1-y2);
                    float tp = ((c3 * 0.5f+c2)*0.5f+c1)*0.5f + c0;
                    float at = Math.Abs(tp);
                    if (at > truePeak) truePeak = at;
                }
                else
                {
                    if (a > truePeak) truePeak = a;
                }

                // 4) K-weighting Stage1: High Shelf
                float hs = hs_b0*v + hs_b1*hx1 + hs_b2*hx2 - hs_a1*hy1 - hs_a2*hy2;
                hx2=hx1; hx1=v;
                hy2=hy1; hy1=hs;

                // Stage2: High Pass (RLB)
                float hp = hp_b0*hs + hp_b1*px1 + hp_b2*px2 - hp_a1*py1 - hp_a2*py2;
                px2=px1; px1=hs;
                py2=py1; py1=hp;

                sumLk += hp * hp;
            }

            kf.hx1=hx1; kf.hx2=hx2; kf.hy1=hy1; kf.hy2=hy2;
            kf.px1=px1; kf.px2=px2; kf.py1=py1; kf.py2=py2;

            rms = (float)Math.Sqrt(sumSq / n);
            return sumLk / n; // block G
        }

        private static float BlockLUFS(float G) => -0.691f + 10f * (float)Math.Log10(G + 1e-10f);
        private static float ToDB(float v) => v <= 1e-6f ? -100f : 20f * (float)Math.Log10(v);
        #endregion

        #region LUFS 累计（Momentary / Integrated）
        private void PushMomentary(ref MeteringData md, float G, int blockSamples,
                                   ref float[]? ring, ref int idx)
        {
            float dur = (float)blockSamples / _sr;
            if (ring == null)
            {
                _mLen = Math.Max(1, (int)Math.Ceiling(0.4f / dur));
                ring = new float[_mLen];
                idx = 0;
            }
            ring[idx] = G;
            idx = (idx + 1) % _mLen;

            float sum = 0;
            for (int i = 0; i < _mLen; i++) sum += ring[i];
            md.lufsMomentary = BlockLUFS(sum / _mLen);
        }

        private void PushIntegrated(ref MeteringData md, float G,
                                    ref float[]? buf, ref int cnt)
        {
            if (buf == null) { buf = new float[1024]; cnt = 0; }
            if (cnt == buf.Length) Array.Resize(ref buf, buf.Length * 2);
            buf[cnt++] = G;

            // ① 绝对门限 -70
            float sumAbs = 0; int cntAbs = 0;
            for (int i = 0; i < cnt; i++)
                if (BlockLUFS(buf[i]) >= AbsoluteGate) { sumAbs += buf[i]; cntAbs++; }

            if (cntAbs == 0) { md.lufsIntegrated = -100; return; }

            float Gabs = sumAbs / cntAbs;
            float relGate = BlockLUFS(Gabs) - 10f;
            float gate = Math.Max(AbsoluteGate, relGate);

            // ② 相对门限
            float sumRel = 0; int cntRel = 0;
            for (int i = 0; i < cnt; i++)
                if (BlockLUFS(buf[i]) >= gate) { sumRel += buf[i]; cntRel++; }

            if (cntRel == 0) { md.lufsIntegrated = -100; return; }
            md.lufsIntegrated = BlockLUFS(sumRel / cntRel);
        }
        #endregion

        #region FFT / 相位 / 频率
        private void EnsureFFT(int size)
        {
            if (!FFTCore.IsPowerOfTwo(size)) throw new ArgumentException("FFT 大小必须是 2 的幂");
            if (_fftBufSize != size)
            {
                _fftL = new Complex[size];
                _fftR = new Complex[size];
                _fftBufSize = size;
            }
        }


        private void ProcessFFT(float[] L, float[] R)
        {
            int N = L.Length, half = N / 2;
            EnsureFFT(N);

            for (int i = 0; i < N; i++)
            {
                _fftL![i] = new Complex(L[i], 0);
                _fftR![i] = new Complex(R[i], 0);
            }

            FFTCore.Compute(_fftL,windowType);
            FFTCore.Compute(_fftR,windowType);

            // 频率轴
            if (_sd.frequencies == null || _sd.frequencies.Length != half)
            {
                _sd.frequencies = new float[half];
                double bw = (double)_sr / N;
                for (int i = 0; i < half; i++) _sd.frequencies[i] = (float)(i * bw);

                _sd.amplitudesLeft = new float[half];
                _sd.amplitudesRight = new float[half];
                _sd.phasesLeft = new float[half];
                _sd.phasesRight = new float[half];
            }
            if (_isLog)
            {
                FFTCore.Do20Log10(_fftL,out _sd.amplitudesLeft);
                FFTCore.Do20Log10(_fftR,out _sd.amplitudesRight);

            }
            else
            {
                FFTCore.GetData(_fftL,out _sd.amplitudesLeft);
                FFTCore.GetData(_fftR,out _sd.amplitudesRight);
            }
          
            UnwrapPhase(_fftL, _sd.phasesLeft!);
            UnwrapPhase(_fftR, _sd.phasesRight!);
        }

        private void UnwrapPhase(Complex[] src, float[] dst)
        {
            int N = src.Length / 2;
            float prev = 0;
            for (int i = 0; i < N; i++)
            {
                double m = src[i].Magnitude;
                float phi = m < 1e-5f
                    ? (i > 0 ? prev : 0f)
                    : (float)Math.Atan2(src[i].Imaginary, src[i].Real);

                if (i > 0)
                {
                    float d = phi - prev;
                    if (d > Math.PI) d -= 2 * MathF.PI;
                    else if (d < -Math.PI) d += 2 * MathF.PI;
                    phi = prev + d;
                }
                dst[i] = phi;
                prev = phi;
            }
        }
        #endregion

        #region 主入口
        /// <summary>
        /// 接收数据
        /// </summary>
        /// <param name="buffer"></param>
        /// <param name="validLength"></param>
        /// <exception cref="InvalidOperationException"></exception>
        public void OnDataRecevice(float[] buffer, int validLength)  
        {
            if (buffer == null || validLength == 0) return;

            int size = validLength, half = size / 2;

            // 原始 buffer 存一下
            if (_sd.buffer == null || _sd.buffer.Length < size)
                _sd.buffer = new float[size];
            Array.Copy(buffer, _sd.buffer, size);

            // 通道分离
            if (_chL == null || _chL.Length < half) { _chL = new float[half]; _chR = new float[half]; }
            for (int i = 0; i < half; i++)
            {
                _chL[i] = buffer[i * 2];
                _chR[i] = buffer[i * 2 + 1];
            }

            // ===== 计量（BS.1770-4）=====
            {
                var mdL = _sd.meteringLeft;
                float GL = MeteringBlock(_chL, ref _kfL,
                            out float rmsL, out float pkL, out float tpL);
                mdL.rms = rmsL; mdL.rmsDB = ToDB(rmsL);
                mdL.peak = pkL; mdL.peakDB = ToDB(pkL);
                mdL.truePeak = tpL; mdL.truePeakDB = ToDB(tpL);
                mdL.lufsBlock = BlockLUFS(GL);
                PushMomentary(ref mdL, GL, half, ref _mRingL, ref _mIdxL);
                PushIntegrated(ref mdL, GL, ref _iG_L, ref _iCntL);
                _sd.meteringLeft = mdL;
                _sd.volumeLeft = rmsL;

                var mdR = _sd.meteringRight;
                float GR = MeteringBlock(_chR, ref _kfR,
                            out float rmsR, out float pkR, out float tpR);
                mdR.rms = rmsR; mdR.rmsDB = ToDB(rmsR);
                mdR.peak = pkR; mdR.peakDB = ToDB(pkR);
                mdR.truePeak = tpR; mdR.truePeakDB = ToDB(tpR);
                mdR.lufsBlock = BlockLUFS(GR);
                PushMomentary(ref mdR, GR, half, ref _mRingR, ref _mIdxR);
                PushIntegrated(ref mdR, GR, ref _iG_R, ref _iCntR);
                _sd.meteringRight = mdR;
                _sd.volumeRight = rmsR;
            }

            // ===== SlidingWindow / ZeroPad =====
            _swL ??= new SlidingWindow(_swSize);
            _swR ??= new SlidingWindow(_swSize);

            float[]? pL = null, pR = null;

            if (_zL == null || _zL.Length != _zeroPadSize)
            { _zL = new float[_zeroPadSize]; _zR = new float[_zeroPadSize]; }

            switch (_fillMode)
            {
                case FillDataType.ZEROPAD:
                    Array.Clear(_zL, 0, _zeroPadSize);
                    Array.Clear(_zR, 0, _zeroPadSize);
                    Array.Copy(_chL, _zL, Math.Min(half, _zeroPadSize));
                    Array.Copy(_chR, _zR, Math.Min(half, _zeroPadSize));
                    pL = _zL; pR = _zR;
                    break;

                case FillDataType.SILDINGWINDOW:
                    _swL.AddData(_chL, half);
                    _swR.AddData(_chR, half);
                    pL = _swL.GetWindow();
                    pR = _swR.GetWindow();
                    break;

                case FillDataType.SILDINGWINDOW_AND_ZEROPAD:
                    if (_swSize > _zeroPadSize) throw new InvalidOperationException("SlidingWindow > ZeroPad");
                    _swL.AddData(_chL, half);
                    _swR.AddData(_chR, half);
                    var wL = _swL.GetWindow();
                    var wR = _swR.GetWindow();
                    Array.Clear(_zL, 0, _zeroPadSize);
                    Array.Clear(_zR, 0, _zeroPadSize);
                    Array.Copy(wL, _zL, wL.Length);
                    Array.Copy(wR, _zR, wR.Length);
                    pL = _zL; pR = _zR;
                    break;

                case FillDataType.ZEROPAD_AND_SILDINGWINDOW:
                    Array.Clear(_zL, 0, _zeroPadSize);
                    Array.Clear(_zR, 0, _zeroPadSize);
                    Array.Copy(_chL, _zL, Math.Min(half, _zeroPadSize));
                    Array.Copy(_chR, _zR, Math.Min(half, _zeroPadSize));
                    _swL.AddData(_zL);
                    _swR.AddData(_zR);
                    pL = _swL.GetWindow();
                    pR = _swR.GetWindow();
                    break;

                case FillDataType.NONE:
                    pL = _chL; pR = _chR;
                    break;
            }

            // ===== FFT =====
            if (pL != null && pR != null)
            {
                int fftSize = pL.Length;
                if (!FFTCore.IsPowerOfTwo(fftSize))
                    fftSize = FFTCore.NextPowerOfTwo(fftSize);

                float[] inL = pL, inR = pR;
                if (pL.Length != fftSize)
                {
                    inL = new float[fftSize];
                    inR = new float[fftSize];
                    Array.Copy(pL, inL, Math.Min(pL.Length, fftSize));
                    Array.Copy(pR, inR, Math.Min(pR.Length, fftSize));
                }

                ProcessFFT(inL, inR);

                // windowBuffer（交织，debug 波形）
                int maxLen = Math.Max(inL.Length, inR.Length);
                if (_sd.windowBuffer == null || _sd.windowBuffer.Length != maxLen * 2)
                    _sd.windowBuffer = new float[maxLen * 2];
                for (int i = 0; i < maxLen; i++)
                {
                    _sd.windowBuffer[i * 2]     = i < inL.Length ? inL[i] : 0;
                    _sd.windowBuffer[i * 2 + 1] = i < inR.Length ? inR[i] : 0;
                }
            }
        }

        public void OnDataRecevice(float[] buffer) => OnDataRecevice(buffer, buffer.Length);
        #endregion
    }
}