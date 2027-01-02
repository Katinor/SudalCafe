using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public sealed class CMobileDisplay : MonoBehaviour
{
    private const int _TARGET_FRAME_RATE = 60;
    private const int _MAX_PIXELS = 1600 * 900;
    private const string _QUALITY_PREF = "SudalCafe.Graphics.Quality";
    private const string _LIGHTWEIGHT_3D_PREF = "SudalCafe.Graphics.Lightweight3D";
    private const float _LIGHTWEIGHT_3D_SCALE = .75f;

    private static readonly CMobilePerformance _performance = new();
    private static EGraphicsQuality _autoQuality;
    private CCafeOtter _otter;
    private CShootingManager _shooting;
    private Vector2Int _displaySize;

    internal static event Action<EGraphicsQuality, EGraphicsQuality> QualityAdjusted;

    internal static EGraphicsQuality Mode { get; private set; }
    internal static EGraphicsQuality Quality { get; private set; } = EGraphicsQuality.High;

    internal static bool IsLowQuality => Quality == EGraphicsQuality.Low;

    public static bool SupportsLightweight3D => Application.isMobilePlatform &&
        (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Vulkan ||
         SystemInfo.graphicsDeviceType == GraphicsDeviceType.Metal);

    public static bool Lightweight3DEnabled { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Apply()
    {
        QualityAdjusted = null;
        Mode = ReadQuality();
        _autoQuality = EGraphicsQuality.High;
        Lightweight3DEnabled = false;
        _performance.ResetSamples();

        ApplyQuality(Mode == EGraphicsQuality.Auto ? _autoQuality : Mode);

        if (!Application.isMobilePlatform) return;

        Application.targetFrameRate = _TARGET_FRAME_RATE;

        var watcher = new GameObject(nameof(CMobileDisplay)).AddComponent<CMobileDisplay>();
        DontDestroyOnLoad(watcher.gameObject);
        watcher.UpdateResolution();
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _otter = FindFirstObjectByType<CCafeOtter>();
        _shooting = FindFirstObjectByType<CShootingManager>(FindObjectsInactive.Include);
        ResetMeasurement();
    }

    private static void ResetMeasurement()
    {
        if (Mode == EGraphicsQuality.Auto) _autoQuality = Quality;

        _performance.ResetSamples();
    }

    private static EGraphicsQuality ReadQuality()
    {
        bool mobile = Application.isMobilePlatform;

        if (mobile && !PlayerPrefs.HasKey(_QUALITY_PREF) && PlayerPrefs.HasKey(_LIGHTWEIGHT_3D_PREF))
            return PlayerPrefs.GetInt(_LIGHTWEIGHT_3D_PREF) != 0 ? EGraphicsQuality.Low : EGraphicsQuality.High;

        int value = PlayerPrefs.GetInt(_QUALITY_PREF);

        if (value >= (int)EGraphicsQuality.High && value <= (int)EGraphicsQuality.Low)
            return (EGraphicsQuality)value;

        return mobile ? EGraphicsQuality.Auto : EGraphicsQuality.High;
    }

    internal static void SetQuality(EGraphicsQuality mode)
    {
        if (Mode == mode || (mode == EGraphicsQuality.Auto && !Application.isMobilePlatform)) return;

        ResetMeasurement();
        Mode = mode;
        ApplyQuality(mode == EGraphicsQuality.Auto ? _autoQuality : mode);
        PlayerPrefs.SetInt(_QUALITY_PREF, (int)mode);
        PlayerPrefs.Save();
    }

    public static void SetLightweight3DEnabled(bool enabled)
    {
        if (SupportsLightweight3D)
            SetQuality(enabled ? EGraphicsQuality.Low : EGraphicsQuality.High);
    }

    private static void ApplyQuality(EGraphicsQuality quality)
    {
        Quality = quality;

        if (!SupportsLightweight3D || Lightweight3DEnabled == IsLowQuality) return;

        Lightweight3DEnabled = IsLowQuality;
        float scale = Lightweight3DEnabled ? _LIGHTWEIGHT_3D_SCALE : 1f;
        ScalableBufferManager.ResizeBuffers(scale, scale);
    }

    private void LateUpdate()
    {
        UpdateResolution();

        if (Mode != EGraphicsQuality.Auto || !Application.isFocused || Time.timeScale <= 0f ||
            CAudioSettingsUI.BlocksGameplayInput) return;

        if (_otter == null || (!_otter.IsWorking && !_otter.CanControlHallCamera)) return;

        if (_autoQuality == Quality)
            _autoQuality = _performance.Sample(Time.unscaledDeltaTime, _TARGET_FRAME_RATE, Quality);

        if (_autoQuality == Quality) return;

        if (_shooting != null && _shooting.isActiveAndEnabled && !_shooting.CanLeaveWorkStation) return;

        EGraphicsQuality previous = Quality;
        ApplyQuality(_autoQuality);
        QualityAdjusted?.Invoke(previous, Quality);
    }

    private void OnApplicationPause(bool paused) => ResetMeasurement();

    private void UpdateResolution()
    {
        Display display = Display.main;
        int width = display.systemWidth;
        int height = display.systemHeight;

        if (width <= 0 || height <= 0) return;

        if (_displaySize.x == width && _displaySize.y == height) return;

        _displaySize = new Vector2Int(width, height);
        ResetMeasurement();

        if (Application.platform == RuntimePlatform.Android)
            Screen.orientation = ScreenOrientation.AutoRotation;

        Vector2Int resolution = GetTargetResolution(width, height);

        if (Screen.width == resolution.x && Screen.height == resolution.y) return;

        Screen.SetResolution(resolution.x, resolution.y, Screen.fullScreen);
    }

    private static Vector2Int GetTargetResolution(int width, int height)
    {
        long pixels = (long)width * height;
        if (pixels <= _MAX_PIXELS) return new Vector2Int(width, height);

        float scale = Mathf.Sqrt((float)_MAX_PIXELS / pixels);
        return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(width * scale)),
            Mathf.Max(1, Mathf.RoundToInt(height * scale)));
    }
}
