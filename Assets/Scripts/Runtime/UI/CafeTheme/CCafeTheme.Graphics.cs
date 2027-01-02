using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CCafeTheme
{
    private const float _NOTICE_DURATION = 2.5f;
    private const float _NOTICE_FADE = .2f;
    private const float _SIDE_HUD_WIDTH = 210f;

    private readonly List<(EGraphicsQuality quality, Image button, TMP_Text caption, GameObject check)>
        _qualityButtons = new();
    private TMP_Text _qualityStatus;
    private TMP_Text _qualityValue;
    private TMP_Text _qualityHint;
    private RectTransform _feverClock;
    private CanvasGroup _qualityNotice;
    private Coroutine _noticeRoutine;

    private void OnEnable()
    {
        CMobileDisplay.QualityAdjusted += ShowQualityNotice;
        CLocale.Changed += RefreshQuality;
    }

    private void OnDisable()
    {
        CMobileDisplay.QualityAdjusted -= ShowQualityNotice;
        CLocale.Changed -= RefreshQuality;

        if (_noticeRoutine != null) StopCoroutine(_noticeRoutine);

        _noticeRoutine = null;

        if (_qualityNotice != null) _qualityNotice.gameObject.SetActive(false);
    }

    private static string QualityName(EGraphicsQuality quality)
    {
        return quality switch
        {
            EGraphicsQuality.High => CLocale.Get("settings.quality.high", "상"),
            EGraphicsQuality.Medium => CLocale.Get("settings.quality.medium", "중"),
            EGraphicsQuality.Low => CLocale.Get("settings.quality.low", "하"),
            _ => CLocale.Get("settings.quality.auto", "자동")
        };
    }

    private static string QualityHint(EGraphicsQuality quality)
    {
        return quality switch
        {
            EGraphicsQuality.High => CLocale.Get("settings.quality.highHint", "빛과 반사를 가장 섬세하게 표현해요."),
            EGraphicsQuality.Medium => CLocale.Get("settings.quality.mediumHint", "화질과 부드러운 움직임의 균형을 맞춰요."),
            EGraphicsQuality.Low => CLocale.Get("settings.quality.lowHint", "빛 번짐과 접촉 음영을 꺼요."),
            _ => CLocale.Get("settings.quality.autoHint", "기기 성능에 맞춰 품질을 조절해요.")
        };
    }

    private void LayoutQuality(RectTransform page, CAudioSettingsUI controller)
    {
        LayoutDecoration(page, "Graphics Icon", "QualityIcon", -145, -77, 28, 28);
        var title = LocalizedText(controller, page, "Graphics Quality", "settings.quality", "그래픽 품질",
            -54, -77, 140, 31, 20);
        title.alignment = TextAlignmentOptions.MidlineLeft;
        title.fontStyle = FontStyles.Normal;
        _qualityStatus = LayoutLabel(page, "Quality Status", 65, -77, 83, 29, 16, _HINT,
            TextAlignmentOptions.MidlineRight);
        var badge = LayoutDecoration(page, "Quality Badge", "QualityBadge", 135, -77, 42, 29);
        _qualityValue = LayoutLabel(badge.rectTransform, "Quality Value", 0, 0, 38, 24, 16, _MILK,
            TextAlignmentOptions.Midline);

        _qualityButtons.Clear();

        if (UnityEngine.Device.Application.isMobilePlatform)
        {
            AddQualityButton(page, EGraphicsQuality.Auto, -113, 100);
            AddQualityButton(page, EGraphicsQuality.High, -23, 76);
            AddQualityButton(page, EGraphicsQuality.Medium, 51, 76);
            AddQualityButton(page, EGraphicsQuality.Low, 125, 76);
        }

        else
        {
            AddQualityButton(page, EGraphicsQuality.High, -108, 106);
            AddQualityButton(page, EGraphicsQuality.Medium, 0, 106);
            AddQualityButton(page, EGraphicsQuality.Low, 108, 106);
        }

        _qualityHint = LayoutLabel(page, "Quality Description", 0, 16, 322, 27, 16, _HINT,
            TextAlignmentOptions.Midline);
        RefreshQuality();
    }

    private void AddQualityButton(RectTransform page, EGraphicsQuality quality, float x, float width)
    {
        var image = LayoutDecoration(page, quality + " Quality", "QualityBase", x, -30, width, 55);
        var rect = image.rectTransform;
        bool auto = quality == EGraphicsQuality.Auto;

        if (auto)
            LayoutDecoration(rect, "Auto Icon", "QualityAuto", -23, -1, 22, 22);

        var caption = LayoutLabel(rect, "Caption", auto ? 12 : 0, -1, auto ? 46 : 58, 31, 20, _INK,
            TextAlignmentOptions.Midline);
        caption.fontStyle = FontStyles.Bold;
        var check = LayoutDecoration(rect, "Selected", "ChoiceLit", width / 2 - 7, -20, 17, 17);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() =>
        {
            CMobileDisplay.SetQuality(quality);
            RefreshQuality();
        });

        _qualityButtons.Add((quality, image, caption, check.gameObject));
    }

    private void RefreshQuality()
    {
        if (_qualityValue == null) return;

        EGraphicsQuality mode = CMobileDisplay.Mode;
        _qualityStatus.text = mode == EGraphicsQuality.Auto
            ? CLocale.Get("settings.quality.current", "현재 품질")
            : CLocale.Get("settings.quality.manual", "직접 선택");
        _qualityValue.text = QualityName(CMobileDisplay.Quality);
        _qualityHint.text = QualityHint(mode);

        bool bloom = CScreenFinish.BloomEnabled;
        _bloomSwitch.interactable = !CMobileDisplay.IsLowQuality;
        _bloomSwitch.SetIsOnWithoutNotify(bloom);
        _optionSwitches[_bloomSwitch.image].label.text = bloom
            ? CLocale.Get("settings.on", "켬")
            : CLocale.Get("settings.off", "끔");

        foreach (var option in _qualityButtons)
        {
            bool selected = option.quality == mode;
            ApplySprite(option.button, selected ? "QualityLit" : "QualityBase");
            option.check.SetActive(selected);
            option.caption.text = QualityName(option.quality);
        }
    }

    private void ShowQualityNotice(EGraphicsQuality previous, EGraphicsQuality current)
    {
        RefreshQuality();

        if (_settingsButton == null || CMobileDisplay.Mode != EGraphicsQuality.Auto) return;

        var settings = _settingsButton.GetComponentInParent<CAudioSettingsUI>(true);

        if (settings == null) return;

        bool reduced = current > previous;
        string message = reduced
            ? CLocale.Get("settings.quality.reduced", "그래픽 품질을 자동으로 낮췄어요.")
            : CLocale.Get("settings.quality.restored", "그래픽 품질을 복구했어요.");

        var paper = LayoutDecoration((RectTransform)settings.transform, "Quality Notice", "Button", 0, 0, 472, 70);
        var rect = paper.rectTransform;

        if (_qualityNotice == null)
        {
            _qualityNotice = paper.gameObject.AddComponent<CanvasGroup>();
            _qualityNotice.blocksRaycasts = false;
            _qualityNotice.interactable = false;
        }

        paper.gameObject.SetActive(true);
        LayoutDecoration(rect, "Auto Icon", "QualityNotice", -189, -1, 37, 37);
        LayoutLabel(rect, "Message", -42, -1, 240, 35, 20, _INK, TextAlignmentOptions.Midline).text = message;
        LayoutDecoration(rect, "Divider", null, 86, -1, 1, 30, keepVisible: true).color = _RUST;
        LayoutLabel(rect, "Previous Quality", 114, -1, 43, 32, 19, _HINT, TextAlignmentOptions.Midline).text =
            QualityName(previous);
        LayoutDecoration(rect, "Arrow", "QualityArrow", 146, -1, 22, 22);
        var badge = LayoutDecoration(rect, "Quality Badge", "QualityBadge", 184, -1, 45, 32);
        LayoutLabel(badge.rectTransform, "New Quality", 0, 0, 42, 28, 19, _MILK, TextAlignmentOptions.Midline).text =
            QualityName(current);

        if (_noticeRoutine != null) StopCoroutine(_noticeRoutine);

        _noticeRoutine = StartCoroutine(PlayQualityNotice(rect));
    }

    private IEnumerator PlayQualityNotice(RectTransform rect)
    {
        float elapsed = 0f;

        while (elapsed < _NOTICE_DURATION && rect != null && !CAudioSettingsUI.BlocksGameplayInput)
        {
            float fade = Mathf.Min(elapsed, _NOTICE_DURATION - elapsed) / _NOTICE_FADE;
            _qualityNotice.alpha = Mathf.SmoothStep(0f, 1f, fade);
            FitQualityNotice(rect, _qualityNotice.alpha);
            elapsed += Time.unscaledDeltaTime;

            yield return null;
        }

        if (rect != null) rect.gameObject.SetActive(false);

        _noticeRoutine = null;
    }

    private void FitQualityNotice(RectTransform rect, float alpha)
    {
        float available = _DESIGN_WIDTH / _mobileScale - 2f * _SIDE_HUD_WIDTH;
        float width = Mathf.Min(available, rect.rect.width);
        float height = rect.rect.height * width / rect.rect.width;
        float left = (_DESIGN_WIDTH - width) * .5f;
        float top = 40f;
        bool business = _otter != null && (_otter.IsWorking || _otter.IsWalkingDuringBusiness);

        if (business)
        {
            if (_mobileScale > 1.28f)
                top = 172f;

            else if (_mobileScale > 1f || _drawer != null && _drawer.isActiveAndEnabled)
                top = 94f;

            else
            {
                top = 12f;
                left = Mathf.Max(left, FeverClockRight());
            }
        }

        Fit(rect, left, top - (1f - alpha) * 8f, width, height, TextAnchor.UpperCenter);
    }

    private float FeverClockRight()
    {
        if (_feverClock == null || !_feverClock.gameObject.activeInHierarchy) return 0f;

        Rect safe = UnityEngine.Device.Screen.safeArea;
        float unit = Mathf.Min(safe.width / _DESIGN_WIDTH, safe.height / _DESIGN_HEIGHT);

        if (unit <= 0f) return 0f;

        float edge = _feverClock.TransformPoint(_feverClock.rect.max).x;

        return _DESIGN_WIDTH * .5f + (edge - safe.center.x) / unit + 6f;
    }
}
