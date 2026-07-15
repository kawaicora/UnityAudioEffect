
using AudioManager;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Vector3 = UnityEngine.Vector3;

public class NAudioFx : MonoBehaviour
{

    [SerializeField]
    [Header("音频设备选择下拉框")]
    TMP_Dropdown deviceSelectDropdown;

    [SerializeField]
    [Header("音频设备通道选择下拉框")]
    TMP_Dropdown channelSelectDropdown;
    [SerializeField]
    [Header("FFT数量倍率率 1~100")]
    int fftCountRate = 50;



    [SerializeField]
    [Header("FFT半径")]
    float radius = 0.2f;

    [SerializeField]
    [Header("FFT强度")]
    float strength = 0.0025f;

    [SerializeField]
    [Header("半径振幅")]
    float radiusStrong = 0.5f;

    [SerializeField]
    [Header("音频FFT预制体")]
    GameObject _prefab;

    [SerializeField]
    [Header("音频FFT预制体大小")]
    public float boxSize = 0.003f;
    [SerializeField]
    [Header("Box颜色渐变映射")]
    private Gradient boxColorGradient;
    [SerializeField]
    [Header("Line颜色渐变映射")]
    private Gradient lineColorGradient;




    [SerializeField]
    [Header("采样率")]
    private int sampleRate = 48000;

    Transform startPointTransform;

    private struct FFTData
    {
        public float[] spectrum;
        public float[] frequency;
    }

    private FFTData fftData;
    bool isShowDiveceSelectBox = true;
    int fftSize; // FFT长度必须是2的幂
    private List<GameObject> fftBoxList = new List<GameObject>();

    float lastRadius;

    float baseValue = 0.001f;

    FFT fft;

    ASIO asio;


    private void LoadData()
    {

        int _fftCountRate = PlayerPrefs.GetInt("fftCountRate");
        float _strength = PlayerPrefs.GetFloat("strength");
        float _radiusStrong = PlayerPrefs.GetFloat("radiusStrong");
        float _scopeRadius = PlayerPrefs.GetFloat("scopeRadius");
        int _scopePointCount = PlayerPrefs.GetInt("scopePointCount");
        if (_fftCountRate > 0)
        {
            fftCountRate = _fftCountRate;
        }
        else
        {
            PlayerPrefs.SetInt("fftCountRate", fftCountRate);
        }
        if (!float.IsNaN(_strength) && _strength > 0)
        {
            strength = _strength;
        }
        else
        {
            PlayerPrefs.SetFloat("strength", strength);
        }
        if (!float.IsNaN(_radiusStrong) && _radiusStrong > 0)
        {
            radiusStrong = _radiusStrong;
        }
        else
        {
            PlayerPrefs.SetFloat("radiusStrong", radiusStrong);
        }
        if (!float.IsNaN(scopeRadius) && scopeRadius > 0)
        {
            scopeRadius = _scopeRadius;
        }
        else
        {
            PlayerPrefs.SetFloat("scopeRadius", scopeRadius);
        }


        PlayerPrefs.Save();
    }
    private void Awake()
    {
        // LoadData();
        fft = new FFT(sampleRate);
        fft.windowType = WindowType.HammingWindow;
        fft.is20xLog10 = false;
        fft.zeroPadSize = 4096;
        fft.slidingWindowSize = 1024;
        fft.fillDataType = FFT.FillDataType.SILDINGWINDOW_AND_ZEROPAD;
        fftData.spectrum = new float[fftSize];
        fftData.frequency = new float[fftSize];
        AddAsioToDropDown();
        DeviceSelectDropdown_OnValueChanged(0);
    }


    private void AddAsioToDropDown()
    {

        List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>();
        foreach (var device in ASIO.GetAllAsioDevice())
        {
            options.Add(new TMP_Dropdown.OptionData(device));
        }
        deviceSelectDropdown.ClearOptions();
        deviceSelectDropdown.AddOptions(options);
        // 注册值改变事件
        deviceSelectDropdown.onValueChanged.AddListener(DeviceSelectDropdown_OnValueChanged);
    }

    private void DeviceSelectDropdown_OnValueChanged(int v)
    {
        // 当用户选择一个选项时，更新显示的文本
        if (v != -1) // -1 表示没有选择任何选项（通常不会出现，因为至少有一个默认选项）
        {
            deviceSelectDropdown.captionText.text = deviceSelectDropdown.options[v].text;
            try
            {
                asio = new ASIO(deviceSelectDropdown.captionText.text, sampleRate);

                if (channelSelectDropdown != null)
                {
                    channelSelectDropdown.gameObject.SetActive(true);
                    List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>();
                    foreach (var channel in asio.GetAllInputChannel())
                    {
                        options.Add(new TMP_Dropdown.OptionData(channel));
                        channelSelectDropdown.ClearOptions();
                        channelSelectDropdown.AddOptions(options);
                    }
                    channelSelectDropdown.onValueChanged.AddListener(ChannelSelectDropdown_OnValueChanged);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError(ex.Message);
            }

        }
        else
        {
            // 如果没有选择任何选项（理论上不应该发生，除非手动设置），则显示默认提示文本
            deviceSelectDropdown.captionText.text = "";
        }
    }

    private void ChannelSelectDropdown_OnValueChanged(int v)
    {
        if (v != -1)
        {
            channelSelectDropdown.captionText.text = channelSelectDropdown.options[v].text;

            int channelIndex = Array.IndexOf(asio.GetAllInputChannel(), channelSelectDropdown.captionText.text);
            asio.Stop();
            asio.Play(channelIndex);

        }

    }
    private void ToggleDeviceSelectBox()
    {
        isShowDiveceSelectBox = !isShowDiveceSelectBox;

        deviceSelectDropdown.transform.parent.gameObject.SetActive(isShowDiveceSelectBox);
    }

    private void Start()
    {


    }

    private void InitFFTBox(int fftSize)
    {


        startPointTransform = gameObject.transform;
        for (int i = 0; i < fftSize; i++)
        {
            GameObject fftInstance = Instantiate(_prefab, startPointTransform);
            fftInstance.transform.localScale = new Vector3(boxSize, boxSize, boxSize);
            // 将fftInstance添加到数组中
            fftBoxList.Add(fftInstance);
        }
    }


    void Update()
    {
        if (asio != null)
        {   //不会卡线程 异步获取数据 不连续在FFT之前
            fft.OnDataRecevice(asio.InputBuffer);
        }
        UpdateBoxFFTEx();
        // DrawVectorscope();
        if (Input.GetKeyDown(KeyCode.Space)) ToggleDeviceSelectBox(); //显示隐藏菜单
        if (Input.GetKeyDown(KeyCode.Z))
        {
            //fftCountRate -
            if (fftCountRate <= 0)
            {
                return;
            }
            fftCountRate -= 1;
            PlayerPrefs.SetInt("fftCountRate", fftCountRate);
            PlayerPrefs.Save();
            Debug.Log($"fftSize改变 {fftCountRate.ToString()}");
        }
        else if (Input.GetKeyDown(KeyCode.X))
        {
            //fftCountRate +
            if (fftCountRate >= 100)
            {
                return;
            }
            fftCountRate += 1;
            PlayerPrefs.SetInt("fftCountRate", fftCountRate);
            PlayerPrefs.Save();
            Debug.Log($"fftCountRate改变 {fftCountRate.ToString()}");
        }
        else if (Input.GetKeyDown(KeyCode.C))
        {
            if (strength <= 0)
            {
                return;
            }
            strength -= 0.001f;
            PlayerPrefs.SetFloat("strength", strength);
            PlayerPrefs.Save();
        }
        else if (Input.GetKeyDown(KeyCode.V))
        {
            strength += 0.001f;
            PlayerPrefs.SetFloat("strength", strength);
            PlayerPrefs.Save();
        }
        else if (Input.GetKeyDown(KeyCode.B))
        {
            if (radiusStrong <= 0)
            {
                return;
            }
            radiusStrong -= 0.01f;
            PlayerPrefs.SetFloat("radiusStrong", radiusStrong);
            PlayerPrefs.Save();
        }
        else if (Input.GetKeyDown(KeyCode.N))
        {
            radiusStrong += 0.01f;
            PlayerPrefs.SetFloat("radiusStrong", radiusStrong);
            PlayerPrefs.Save();
        }

        else if (Input.GetKeyDown(KeyCode.A))
        {
            if (scopeRadius <= 0)
            {
                return;
            }
            scopeRadius -= 0.01f;
            PlayerPrefs.SetFloat("scopeRadius", scopeRadius);
            PlayerPrefs.Save();
        }
        else if (Input.GetKeyDown(KeyCode.S))
        {
            scopeRadius += 0.01f;
            PlayerPrefs.SetFloat("scopeRadius", scopeRadius);
            PlayerPrefs.Save();
        }
        //else if (Input.GetKeyDown(KeyCode.D))
        //{
        //    if (scopePointCount <= 0)
        //    {
        //        return;
        //    }
        //    scopePointCount -= 1;
        //    PlayerPrefs.SetInt("scopePointCount", scopePointCount);
        //    PlayerPrefs.Save();
        //}
        //else if (Input.GetKeyDown(KeyCode.F))
        //{
        //    scopePointCount += 1;
        //    PlayerPrefs.SetInt("scopePointCount", scopePointCount);
        //    PlayerPrefs.Save();
        //}

    }
    private void UpdateBoxFFTEx()
    {
        if (fft.spectrumData.frequencies == null || fft.spectrumData.amplitudesLeft == null || fft.spectrumData.amplitudesRight == null) return;

        float mixerPower = (fft.spectrumData.volumeLeft + fft.spectrumData.volumeRight) / 2 * radiusStrong;
        lastRadius = radius + mixerPower;
        startPointTransform = gameObject.transform;

 
        // 2. Generate Upsampled Data List
        // Respect fftCountRate
        int rawLimit = (int)(fft.spectrumData.frequencies.Length * ((float)fftCountRate / 100f));
        List<float> displayData = new List<float>();


        // We combine Left and Right into one sequence
        // Left Channel
        AddChannelData(displayData, fft.spectrumData.amplitudesLeft, fft.spectrumData.frequencies, rawLimit);

        // Right Channel
        AddChannelData(displayData, fft.spectrumData.amplitudesRight, fft.spectrumData.frequencies, rawLimit);
        // 3. Init Boxes
        if (fftBoxList.Count != displayData.Count)
        {
            if (fftBoxList.Count > 0)
            {
                for (int i = 0; i < fftBoxList.Count; i++)
                {
                    Destroy(fftBoxList[i]);
                }
                fftBoxList.Clear();
            }
            InitFFTBox(displayData.Count);
        }

        // 4. Update Boxes
        for (int i = 0; i < displayData.Count; i++)
        {
            float angle = i * (2 * Mathf.PI / displayData.Count);
            float x = Mathf.Cos(angle) * lastRadius;
            float y = Mathf.Sin(angle) * lastRadius;

            fftBoxList[i].transform.position = startPointTransform.position + new Vector3(x, y, 0);

            float rawVal = displayData[i] * strength;
            float curVal = baseValue + rawVal;

            fftBoxList[i].transform.localScale = new Vector3(boxSize, curVal, boxSize);
            fftBoxList[i].transform.LookAt(startPointTransform);
            fftBoxList[i].transform.Rotate(new Vector3(90, 0, 0));

            float normalizedValue = Mathf.Clamp01((curVal - baseValue) / (1 - baseValue));
            Color emissionColor = boxColorGradient.Evaluate(normalizedValue);

            Renderer renderer = fftBoxList[i].GetComponent<Renderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.EnableKeyword("_EMISSION");
                renderer.material.SetColor("_EmissionColor", emissionColor);
            }
        }
    }

    private void UpdateBoxFFT()
    {
        if (fft.spectrumData.frequencies == null || fft.spectrumData.amplitudesLeft == null || fft.spectrumData.amplitudesRight == null) return;

        float mixerPower = (fft.spectrumData.volumeLeft + fft.spectrumData.volumeRight) / 2 * radiusStrong;
        lastRadius = radius + mixerPower;
        startPointTransform = gameObject.transform;

        // 1. Prepare Splines (0-500Hz)
        float hzPerBin = fft.spectrumData.frequencies.Length > 1 ? fft.spectrumData.frequencies[1] - fft.spectrumData.frequencies[0] : 10f;
        int max500HzIndex = (int)(500.0f / hzPerBin) + 2;
        if (max500HzIndex > fft.spectrumData.frequencies.Length) max500HzIndex = fft.spectrumData.frequencies.Length;

        CubicSpline splineLeft = null;
        CubicSpline splineRight = null;

        if (max500HzIndex > 4)
        {
            float[] xVals = new float[max500HzIndex];
            float[] yValsLeft = new float[max500HzIndex];
            float[] yValsRight = new float[max500HzIndex];
            for (int k = 0; k < max500HzIndex; k++)
            {
                xVals[k] = fft.spectrumData.frequencies[k];
                yValsLeft[k] = fft.spectrumData.amplitudesLeft[k];
                yValsRight[k] = fft.spectrumData.amplitudesRight[k];
            }
            splineLeft = new CubicSpline(xVals, yValsLeft);
            splineRight = new CubicSpline(xVals, yValsRight);
        }

        // 2. Generate Upsampled Data List
        // Respect fftCountRate
        int rawLimit = (int)(fft.spectrumData.frequencies.Length * ((float)fftCountRate / 100f));
        List<float> displayData = new List<float>();

        //// We combine Left and Right into one sequence
        //// Left Channel
        AddChannelData(displayData, fft.spectrumData.amplitudesLeft, fft.spectrumData.frequencies, rawLimit, splineLeft, 500f, hzPerBin);

        //// Right Channel
        AddChannelData(displayData, fft.spectrumData.amplitudesRight, fft.spectrumData.frequencies, rawLimit, splineRight, 500f, hzPerBin);

        fftSize = displayData.Count;

        // 3. Init Boxes
        if (fftBoxList.Count != fftSize)
        {
            if (fftBoxList.Count > 0)
            {
                for (int i = 0; i < fftBoxList.Count; i++)
                {
                    Destroy(fftBoxList[i]);
                }
                fftBoxList.Clear();
            }
            InitFFTBox(fftSize);
        }

        // 4. Update Boxes
        for (int i = 0; i < fftSize; i++)
        {
            float angle = i * (2 * Mathf.PI / fftSize);
            float x = Mathf.Cos(angle) * lastRadius;
            float y = Mathf.Sin(angle) * lastRadius;

            fftBoxList[i].transform.position = startPointTransform.position + new Vector3(x, y, 0);

            float rawVal = displayData[i] * strength;
            float curVal = baseValue + rawVal;

            fftBoxList[i].transform.localScale = new Vector3(boxSize, curVal, boxSize);
            fftBoxList[i].transform.LookAt(startPointTransform);
            fftBoxList[i].transform.Rotate(new Vector3(90, 0, 0));

            float normalizedValue = Mathf.Clamp01((curVal - baseValue) / (1 - baseValue));
            Color emissionColor = boxColorGradient.Evaluate(normalizedValue);

            Renderer renderer = fftBoxList[i].GetComponent<Renderer>();
            if (renderer != null && renderer.material != null)
            {
                renderer.material.EnableKeyword("_EMISSION");
                renderer.material.SetColor("_EmissionColor", emissionColor);
            }
        }
    }

    private void AddChannelData(List<float> list, float[] amplitudes, float[] frequencies, int limit, CubicSpline spline = null, float cutoffHz = 0, float hzPerBin=0)
    {
        for (int i = 0; i < limit; i++)
        {
            float freq = frequencies[i];

            // If < 500Hz, Insert 4 points (Upsample 4x)
            if (freq < cutoffHz && spline != null)
            {
                for (int sub = 0; sub < 4; sub++)
                {
                    float offset = sub * 0.25f * hzPerBin;
                    float interpFreq = freq + offset;
                    float val = spline.Interpolate(interpFreq);
                    if (val < 0) val = 0;
                    list.Add(val);
                }
            }
            else
            {
                list.Add(amplitudes[i]);
            }
        }
    }

    ////***************************
    //// ========== 矢量示波器核心参数（专业配置） ==========
    //[Header("矢量示波器（原生完整圆形）")]
    //[SerializeField] private LineRenderer vectorscopeLine; // 拖拽赋值
    //[SerializeField] private float scopeRadius = 1f; // 示波器半径
    ///*[SerializeField] */private int scopePointCount = 1024; // 点数量（越多越密集）
    ////[SerializeField] private float scopePointSize = 0.01f; // 点大小

    //private bool isInitVectorscope = false;

    //// ========== 初始化矢量示波器（原生完整圆形） ==========
    //private void InitVectorscope()
    //{
    //    if (vectorscopeLine == null) return;

    //    // 初始化LineRenderer为完整圆形所需的点数
    //    vectorscopeLine.positionCount = scopePointCount;
    //    vectorscopeLine.widthMultiplier = 0.05f;
    //    //vectorscopeLine.material = new Material(Shader.Find("Unlit/Color"));
    //    //vectorscopeLine.material.color = scopeColor;
    //    vectorscopeLine.useWorldSpace = false; // 局部坐标（中心在物体原点）
    //    vectorscopeLine.loop = true; // 非闭合线（原生矢量示波器是离散点连成的线）
    //                                  //vectorscopeLine.startColor = scopeColor;
    //                                  //vectorscopeLine.endColor = scopeColor;
    //    isInitVectorscope = true;
    //}

    //// ========== 绘制原生完整圆形矢量示波器（匹配专业设备） ==========
    //private void DrawVectorscope()
    //{
    //    // 初始化检查
    //    if (!isInitVectorscope) InitVectorscope();
    //    if (!isInitVectorscope || fft.spectrumData.buffer == null || fft.spectrumData.buffer.Length < 2) return;

    //    // 1. 拆分原始左右声道采样（原生数据，不做任何运算）
    //    int channelCount = 2;
    //    int sampleCount = fft.spectrumData.buffer.Length / channelCount;
    //    float[] leftChannel = new float[sampleCount];
    //    float[] rightChannel = new float[sampleCount];

    //    for (int i = 0; i < sampleCount; i++)
    //    {
    //        leftChannel[i] = fft.spectrumData.buffer[i * channelCount];     // 左声道原始采样
    //        rightChannel[i] = fft.spectrumData.buffer[i * channelCount + 1]; // 右声道原始采样
    //    }

    //    // 2. 计算采样步长（均匀取点，避免数据量过大）
    //    int step = Mathf.Max(1, sampleCount / scopePointCount);

    //    // 3. 绘制原生完整圆形矢量点（专业公式）
    //    for (int i = 0; i < scopePointCount; i++)
    //    {
    //        // 确保采样索引不越界
    //        int sampleIndex = i * step;
    //        sampleIndex = Mathf.Clamp(sampleIndex, 0, sampleCount - 1);

    //        // 原生矢量示波器公式：X=右声道，Y=左声道（直接映射，无额外运算）
    //        float x = rightChannel[sampleIndex] * scopeRadius; // 横向轴=右声道
    //        float y = leftChannel[sampleIndex] * scopeRadius;  // 纵向轴=左声道

    //        // 限制坐标在圆形范围内（可选，防止超出示波器边界）
    //        //x = Mathf.Clamp(x, -scopeRadius, scopeRadius);
    //        //y = Mathf.Clamp(y, -scopeRadius, scopeRadius);

    //        // 设置点位置（局部坐标，中心在物体原点）
    //        vectorscopeLine.SetPosition(i, new Vector3(x, y, 0.5f));
    //    }
    //    // 使用渐变映射表获取颜色
    //    float normalizedValue = Mathf.Clamp01((fft.spectrumData.volumeLeft + fft.spectrumData.volumeRight) / 2);
    //    Color emissionColor = lineColorGradient.Evaluate(normalizedValue);

    //    if (vectorscopeLine != null)
    //    {
    //        // 启用材质的发光属性
    //        vectorscopeLine.material.EnableKeyword("_EMISSION");

    //        // 设置发射颜色
    //        vectorscopeLine.material.SetColor("_EmissionColor", emissionColor);
    //        vectorscopeLine.material.SetColor("_FresnelColor", emissionColor);
    //    }
    //}
    // ========== 绘制 3D 环形矢量示波器（立体圆环版） ==========
    //***************************
    // ========== 矢量示波器核心参数（专业配置） ==========
    [Header("矢量示波器（3D 旋转环绕版）")]
    [SerializeField] private LineRenderer vectorscopeLine;
    [SerializeField] private float scopeRadius = 1f;       // 矢量点强度
    [SerializeField] private float circleRadius = 2f;      // 3D 圆环半径
    [SerializeField] private int scopePointCount = 1024;
    [SerializeField] private float lineWidth = 0.05f;

    private int _sampleCount;
    private float[] _leftChannel;
    private float[] _rightChannel;
    private bool _isVectorscopeReady;

    // ========== 初始化矢量示波器 ==========
    private void InitVectorscope()
    {
        if (vectorscopeLine == null)
        {
            Debug.LogWarning("vectorscopeLine 未赋值");
            _isVectorscopeReady = false;
            return;
        }

        vectorscopeLine.positionCount = scopePointCount;
        vectorscopeLine.widthMultiplier = lineWidth;
        vectorscopeLine.useWorldSpace = false;
        vectorscopeLine.loop = true;
        _isVectorscopeReady = true;
    }

    // ========== 3D 旋转环绕矢量示波器 ==========
    private void DrawVectorscope()
    {
        if (!_isVectorscopeReady) InitVectorscope();
        if (!_isVectorscopeReady || fft?.spectrumData.buffer == null || fft.spectrumData.buffer.Length < 2)
            return;

        int channelCount = 2;
        int newSampleCount = fft.spectrumData.buffer.Length / channelCount;

        if (_leftChannel == null || _rightChannel == null || _sampleCount != newSampleCount)
        {
            _sampleCount = newSampleCount;
            _leftChannel = new float[_sampleCount];
            _rightChannel = new float[_sampleCount];
        }

        for (int i = 0; i < _sampleCount; i++)
        {
            _leftChannel[i] = fft.spectrumData.buffer[i * channelCount];
            _rightChannel[i] = fft.spectrumData.buffer[i * channelCount + 1];
        }

        int step = Mathf.Max(1, _sampleCount / scopePointCount);
        float angleStep = 2 * Mathf.PI / scopePointCount;

        // 核心：每个点 → 旋转一圈 → 形成 3D 圆环
        for (int i = 0; i < scopePointCount; i++)
        {
            int sampleIndex = Mathf.Clamp(i * step, 0, _sampleCount - 1);

            // 矢量示波器原始数据
            float vectorX = _rightChannel[sampleIndex] * scopeRadius;
            float vectorY = _leftChannel[sampleIndex] * scopeRadius;

            // 3D 环绕角度
            float angle = i * angleStep;

            // ===================== 真正 3D 核心 =====================
            float x = (circleRadius + vectorX) * Mathf.Cos(angle);
            float y = vectorY;
            float z = (circleRadius + vectorX) * Mathf.Sin(angle);

            vectorscopeLine.SetPosition(i, new Vector3(x, y, z));
        }

        // 颜色发光
        float avgVolume = Mathf.Clamp01((fft.spectrumData.volumeLeft + fft.spectrumData.volumeRight) * 0.5f);
        Color emissionColor = lineColorGradient.Evaluate(avgVolume);

        if (vectorscopeLine != null)
        {
            var mat = vectorscopeLine.material;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor);
            mat.SetColor("_FresnelColor", emissionColor);
        }
    }
    public void Stop()
    {
        asio.Stop();
    }

    public void OnDestroy()
    {
        asio.Stop();

    }
    public void OnApplicationQuit()
    {
        asio.Stop();

    }
}


