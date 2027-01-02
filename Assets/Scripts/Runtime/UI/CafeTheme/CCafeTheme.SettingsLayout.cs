using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CCafeTheme
{
    private const float _COMPACT_ASPECT = 1.09f;
    private const float _SETTINGS_WIDTH = 958f;
    private const float _SETTINGS_HEIGHT = 600f;

    private RectTransform _soundPage;
    private RectTransform _displayPage;
    private RectTransform _settingsTabs;
    private Image _soundTab;
    private Image _displayTab;
    private Toggle _bloomSwitch;
    private bool _showDisplay = true;

    private void LayoutSettingsPages(RectTransform panel, CAudioSettingsUI controller)
    {
        _soundPage = MakeSettingsGroup(panel, "Sound Page");
        _displayPage = MakeSettingsGroup(panel, "Display Page");
        _settingsTabs = MakeSettingsGroup(panel, "Settings Tabs");
        _soundTab = MakeSettingsTab(controller, "Sound Tab", "settings.sound", "소리", -94, false);
        _displayTab = MakeSettingsTab(controller, "Display Tab", "settings.display", "화면", 94, true);
        _settingsTabs.gameObject.SetActive(false);

        SetRect(_soundPage, -189, 0, 456, _SETTINGS_HEIGHT);
        SetRect(_displayPage, 257, 0, 322, _SETTINGS_HEIGHT);
        SetRect(_settingsTabs, 0, -217, 380, 54);

        LocalizedText(controller, _soundPage, "Sound Section Heading", "settings.sound", "소리", 0, -192, 200, 34, 21);
        LayoutVolumeRow(panel, "Music", "BGM Volume", -126, controller);
        LayoutVolumeRow(panel, "Effects", "SE Volume", -53, controller);
        LocalizedText(controller, _soundPage, "Friends Performance Heading", "settings.friends", "친구들의 연주",
            0, 31, 240, 40, 21);
        var instruments = MoveSetting(panel, _soundPage, "Band Instrument Test", 0, 153, 452, 149);
        LayoutBandCards(instruments, controller);
        LayoutSettingsRule(_soundPage, "Sound", -192, 59, 228);
        LayoutSettingsRule(_soundPage, "Friends", 31, 74, 228);

        LocalizedText(controller, _displayPage, "Display Section Heading", "settings.display", "화면",
            0, -192, 200, 34, 21);
        LayoutSettingsRule(_displayPage, "Display", -192, 59, 161);
        var quality = MakeSettingsGroup(_displayPage, "Graphics");
        bool mobile = UnityEngine.Device.Application.isMobilePlatform;
        SetRect(quality, 0, mobile ? -76 : -48, 322, 144);
        var line = new Color32(202, 122, 52, 105);
        float dividerY = mobile ? -39 : 2;
        LayoutDecoration(_displayPage, "Quality Divider", null, 0, dividerY, 322, 1, keepVisible: true).color = line;
        LayoutDecoration(_displayPage, "Language Divider", null, 0, 118, 322, 1, keepVisible: true).color = line;

        _bloomSwitch = LayoutSwitch(panel, controller, "Bloom", "settings.bloom", "빛 번짐", mobile ? -9 : 60);

        if (mobile)
        {
            LayoutSwitch(panel, controller, "Shadow Lite", "settings.shadows", "그림자 경량화", 39);
            LayoutSwitch(panel, controller, "Safe Area", "settings.safearea", "세이프 에어리어", 87);
        }

        LayoutQuality(quality, controller);
        LayoutLanguage(panel, controller);

        var quit = MoveSetting(panel, _displayPage, "Quit Game", 0, 213, 224, 60);
        ApplySprite(quit.GetComponent<Image>(), "Button");
        LocalizedText(controller, quit, "Localized Quit", "settings.quit", "게임 종료", 0, -2, 192, 38, 20);

        foreach (var text in panel.GetComponentsInChildren<TMP_Text>(true))
        {
            text.verticalAlignment = VerticalAlignmentOptions.Geometry;
            text.margin = Vector4.zero;
        }

        panel.GetComponent<Image>().type = Image.Type.Simple;
    }

    private void LayoutLanguage(RectTransform panel, CAudioSettingsUI controller)
    {
        var languageLabel = LocalizedText(controller, _displayPage, "Language Settings Heading", "settings.language",
            "언어 설정", -71, 153, 170, 33, 18);
        languageLabel.alignment = TextAlignmentOptions.MidlineLeft;
        languageLabel.fontStyle = FontStyles.Normal;
        var dropdown = MoveSetting(panel, _displayPage, "Language Dropdown", 84, 153, 153, 50);
        LayoutChild(dropdown, "Language Caption", -10, -1, 102, 36);
        dropdown.Find("Language Chevron").GetComponent<RectTransform>().anchoredPosition = new Vector2(43, 0);
        SetRect(dropdown.GetComponent<TMP_Dropdown>().itemText.rectTransform, 0, 0, 130, 38);

        foreach (var label in dropdown.GetComponentsInChildren<TMP_Text>(true))
            label.maxVisibleCharacters = int.MaxValue;
    }

    private Toggle LayoutSwitch(RectTransform panel, CAudioSettingsUI controller, string item, string key,
        string korean, float y)
    {
        var row = MoveSetting(panel, _displayPage, item, 0, y, 320, 46);
        var label = LocalizedText(controller, row, "Localized Option Name", key, korean, -52, 0, 208, 36, 18);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.fontStyle = FontStyles.Normal;
        var control = LayoutChild(row, item + " Switch", 117, 0, 84, 38);
        var toggle = control.GetComponent<Toggle>();
        toggle.transition = Selectable.Transition.None;
        var thumb = control.Find("Thumb");

        if (thumb != null) thumb.GetComponent<Image>().enabled = false;

        var caption = LayoutLabel(control, "Localized Switch State", 0, 0, 43, 30, 16, _MILK);
        controller.RegisterLocalizedSwitch(toggle, caption);
        _optionSwitches[toggle.image] = (toggle, caption);
        _dynamicImages.Add((toggle.image, toggle.name));

        return toggle;
    }

    private static RectTransform MakeSettingsGroup(RectTransform panel, string name)
    {
        var group = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        group.gameObject.layer = panel.gameObject.layer;
        group.SetParent(panel, false);

        return group;
    }

    private static RectTransform MoveSetting(RectTransform panel, RectTransform page, string name,
        float x, float y, float width, float height)
    {
        var rect = (RectTransform)panel.Find(name);
        rect.SetParent(page, false);

        return SetRect(rect, x, y, width, height);
    }

    private static void LayoutSettingsRule(RectTransform page, string name, float y, float gap, float width)
    {
        float center = (width + gap) * .5f;
        LayoutDecoration(page, name + " Left Rule", "SettingsRule", -center, y, width - gap, 16);
        var right = LayoutDecoration(page, name + " Right Rule", "SettingsRule", center, y, width - gap, 16);
        right.rectTransform.localScale = new Vector3(-1, 1, 1);
    }

    private Image MakeSettingsTab(CAudioSettingsUI controller, string name, string key, string korean, float x,
        bool display)
    {
        var tab = LayoutDecoration(_settingsTabs, name, "QualityBase", x, 0, 177, 52);
        LocalizedText(controller, tab.rectTransform, "Title", key, korean, 0, -1, 152, 36, 20);
        tab.raycastTarget = true;
        var button = tab.gameObject.AddComponent<Button>();
        button.targetGraphic = tab;
        button.onClick.AddListener(() => SelectSettingsPage(display));

        return tab;
    }

    private void SelectSettingsPage(bool display)
    {
        _showDisplay = display;
        _displayPage.gameObject.SetActive(display);
        _soundPage.gameObject.SetActive(!display);
        ApplySprite(_displayTab, display ? "QualityLit" : "QualityBase");
        ApplySprite(_soundTab, display ? "QualityBase" : "QualityLit");
    }

    private void FitSoundPanel(RectTransform panel)
    {
        if (_settingsTabs != null)
        {
            Rect safe = UnityEngine.Device.Screen.safeArea;
            bool compact = safe.width < _COMPACT_ASPECT * safe.height;

            if (compact != _settingsTabs.gameObject.activeSelf)
            {
                _settingsTabs.gameObject.SetActive(compact);
                panel.Find("Localized Settings Divider").gameObject.SetActive(!compact);
                panel.sizeDelta = compact
                    ? new Vector2(554, 690)
                    : new Vector2(_SETTINGS_WIDTH, _SETTINGS_HEIGHT);
                LayoutChild(panel, "Localized Settings Header", 0, compact ? -286 : -252, 234, 72);
                LayoutChild(panel, "Close Audio Settings", compact ? 211 : 408, compact ? -284 : -242, 54, 56);
                SetRect(_soundPage, compact ? 0 : -189, compact ? 49 : 0, 456, _SETTINGS_HEIGHT);
                SetRect(_displayPage, compact ? 0 : 257, compact ? 49 : 0, 322, _SETTINGS_HEIGHT);

                if (compact)
                    SelectSettingsPage(_showDisplay);

                else
                {
                    _displayPage.gameObject.SetActive(true);
                    _soundPage.gameObject.SetActive(true);
                }
            }
        }

        FitSettingsPanel(panel, panel.rect.width, panel.rect.height);
    }
}
