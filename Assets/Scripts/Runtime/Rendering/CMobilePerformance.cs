using UnityEngine;

internal enum EGraphicsQuality
{
    Auto = 0,
    High = 1,
    Medium = 2,
    Low = 3
}

internal sealed class CMobilePerformance
{
    private const float _SAMPLE_SECONDS = 5f;
    private const float _MAX_FRAME_TIME = .25f;
    private const float _SLOW_RATIO = .85f;
    private const float _STABLE_RATIO = .95f;
    private const int _SLOW_SAMPLES = 2;
    private const int _STABLE_SAMPLES = 6;

    private int _frames;
    private double _elapsed;
    private int _slowSamples;
    private int _stableSamples;

    internal void ResetSamples()
    {
        _elapsed = 0f;
        _frames = 0;
        _slowSamples = 0;
        _stableSamples = 0;
    }

    internal EGraphicsQuality Sample(float deltaTime, int targetRate, EGraphicsQuality current)
    {
        if (deltaTime <= 0f) return current;

        _elapsed += Mathf.Min(deltaTime, _MAX_FRAME_TIME);
        _frames++;

        if (_elapsed < _SAMPLE_SECONDS) return current;

        float rate = (float)(_frames / _elapsed);
        _elapsed = 0f;
        _frames = 0;

        int refresh = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
        float limit = refresh > 0 ? (float)refresh / Mathf.CeilToInt((float)refresh / targetRate) : targetRate;
        float ratio = rate / limit;

        _slowSamples = ratio < _SLOW_RATIO ? _slowSamples + 1 : 0;
        _stableSamples = ratio >= _STABLE_RATIO ? _stableSamples + 1 : 0;

        if (_slowSamples >= _SLOW_SAMPLES && current < EGraphicsQuality.Low)
            current++;

        else if (_stableSamples >= _STABLE_SAMPLES && current > EGraphicsQuality.High)
            current--;

        else return current;

        ResetSamples();

        return current;
    }
}
