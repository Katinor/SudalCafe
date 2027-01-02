using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CCafeTheme
{
    private static readonly Color _ACTION_SELECTED = new Color32(127, 84, 43, 255);
    private static readonly Color _ACTION_DISABLED = new Color32(39, 47, 51, 245);

    private void LayoutMoveStick(Image pad)
    {
        var thumb = pad.transform.Find("Joystick/Thumb");
        var caption = pad.transform.Find("Label");

        if (thumb == null || caption == null)
            return;

        ApplySprite(pad, "MovePad");
        ApplySprite(thumb.GetComponent<Image>(), "MoveThumb");

        var label = caption.GetComponent<TMP_Text>();
        label.rectTransform.SetParent(thumb, false);
        label.rectTransform.anchoredPosition = Vector2.zero;
        label.alignment = TextAlignmentOptions.Midline;
        label.color = _INK;
    }

    private void UpdateGuides()
    {
        if (_movementGuide == null || !_movementGuide.gameObject.activeInHierarchy)
            return;

        if (UnityEngine.Device.Application.isMobilePlatform)
        {
            if (_mobileScale > 1f)
            {
                const float width = 270f;
                float margin = (_DESIGN_WIDTH - _DESIGN_WIDTH / _mobileScale) * 0.5f + 24f;
                float left = Mathf.Max(228f, margin);
                Fit(_movementGuide.rectTransform, left, 372, width, 60);

                if (_cameraGuide != null)
                    Fit(_cameraGuide.rectTransform, _DESIGN_WIDTH - left - width, 372, width, 60);
            }

            else
            {
                _movementGuide.rectTransform.localScale = Vector3.one;

                if (_cameraGuide != null)
                    _cameraGuide.rectTransform.localScale = Vector3.one;
            }

            return;
        }

        ShowGuide(_movementGuide, true);

        if (_cameraGuide != null)
            ShowGuide(_cameraGuide, false);

        if (_startPointer == null)
        {
            var parent = (RectTransform)_movementGuide.transform.parent;
            _startPointer = LayoutDecoration(parent, "Start Pointer", "Hand", 0, 0, 44, 44);
            _startPointer.transform.SetParent(_movementGuide.transform, false);
        }

        Fit(_startPointer.rectTransform, 690, 636 + Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f) * 3, 44, 44,
            TextAnchor.LowerCenter);
    }

    private static void ShowGuide(Image image, bool left)
    {
        image.transform.Find("Control Diagram").GetComponent<Image>().enabled = false;
        image.transform.Find("Control Caption").GetComponent<TMP_Text>().enabled = false;
        image.enabled = true;
        ApplySprite(image, left ? "GuideLeft" : "GuideRight");
        image.color = Color.white;
        image.preserveAspect = false;
        image.raycastTarget = false;
        image.rectTransform.sizeDelta = new Vector2(162, 119);
        Fit(image.rectTransform, left ? 399 : 727, 239, 162, 119);
    }

    private static void DrawHud(Image image, string art, float x, float y,
        TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        ApplySprite(image, art);
        var original = LoadSprite(art);
        var size = (original != null ? original : image.overrideSprite).rect.size * 0.5f;
        if (CLocale.Language == "en")
        {
            if (art == "Shop" || art == "Arrange")
            {
                size.x += 18f;
                if (art == "Arrange") x += 18f;
            }
            else if (art == "Book" || art == "FriendBook" || art == "StampBook"
                || art == "RecipeBtn" || art == "FriendBookBtn" || art == "StampBookBtn")
            {
                size.x += 14f;
                x -= 14f;
            }
        }
        Fit(image.rectTransform, x, y, size.x, size.y, anchor);
    }

    private void DrawBookEntry(Image image, string art, int slot, CGameManager manager)
    {
        if (_drawer != null && _drawer.isActiveAndEnabled)
            DrawHud(image, art + "Btn", 899, 15 + slot * 62, TextAnchor.UpperRight);
        else if (manager?.CanManageFurniture == true)
            DrawHud(image, art, 1097, 105 + slot * 62, TextAnchor.UpperRight);
        else
            DrawHud(image, art + "Btn", 1098, 106 + slot * 62, TextAnchor.UpperRight);
    }

    private void LayoutTutorial(Image image)
    {
        TMP_Text body = image.GetComponentInChildren<TMP_Text>(true);

        if (body == null)
            return;

        bool opening = CGameManager.Instance != null && CGameManager.Instance.TutorialCheck(0, isDay: false);
        body.maxVisibleCharacters = opening ? 0 : int.MaxValue;

        if (opening)
        {
            DrawHud(image, "Intro", 466, 466);

            return;
        }

        var rect = image.rectTransform;

        if (rect.anchorMin.x == 0f && rect.sizeDelta.x < 350f)
        {
            ApplySprite(image, "HelpSide");
            rect.sizeDelta = new Vector2(317, 127);
            Fit(rect, 14.5f, 31.5f, 317, 127, TextAnchor.UpperLeft);
            body.fontSizeMax = 19;
            body.color = _INK;

            return;
        }

        bool wideGuide = rect.anchorMin.y == 0 && rect.anchoredPosition.y > 110;
        bool hallGuide = rect.anchorMin.y == 0.5f;

        if (!hallGuide && !wideGuide && rect.anchorMin.y > 0)
        {
            ApplySprite(image, "HelpTop");
            rect.sizeDelta = new Vector2(306, 72);
            Fit(rect, 744, 190, 306, 72);
            body.fontSizeMax = 18;
            body.color = _INK;

            return;
        }

        string key = hallGuide ? "GuideNight" : wideGuide ? "GuideWide" : "GuideBrew";
        ApplySprite(image, key);
        Vector2 size = image.overrideSprite.rect.size * 0.5f;
        float center = _DESIGN_WIDTH * 0.5f;

        if (!hallGuide && _mobileScale > 1f && _drawer != null && _drawer.isActiveAndEnabled)
        {
            float drawerWidth = _drawer.rectTransform.rect.width + 10f;
            float available = _DESIGN_WIDTH / _mobileScale - drawerWidth;
            size.x = Mathf.Min(size.x, available - 32f);
            center -= drawerWidth * 0.5f;
        }

        rect.sizeDelta = size;
        Fit(rect, center - size.x * 0.5f, hallGuide ? 452 : wideGuide ? 488 : 614, size.x, size.y);
        body.fontSizeMax = wideGuide ? 22 : 21;
        body.alignment = TextAlignmentOptions.Center;
        body.color = _INK;
    }

    private void Refresh(Image image, string name)
    {
        if (RefreshPanel(image, name))
            return;

        if (name == "Furniture Toolbar")
        {
            LayoutFurnitureBar(image);

            return;
        }

        if (name == "Placement Hint Background")
        {
            LayoutPlacementHint(image);

            return;
        }

        if (name == "축음기" || name == "축음기  [F]")
        {
            HideLabel(image);
            DrawHud(image, "OpenMusic", 18, 86, TextAnchor.UpperLeft);

            return;
        }

        if (name == "Sell" || name == "Cancel" || name == "Upgrade")
        {
            bool selected = image.color == _ACTION_SELECTED;
            bool locked = name == "Upgrade" && image.color == _ACTION_DISABLED;

            ApplySprite(image, selected ? "Gold" : "Button");
            image.color = locked ? new Color(0.87f, 0.82f, 0.74f) : Color.white;
            var text = image.GetComponentInChildren<TMP_Text>();

            if (text != null)
                text.color = _COFFEE;

            return;
        }

        if (name.StartsWith("Drink Slot "))
        {
            LayoutDrinkSlot(image);

            return;
        }

        if (name.StartsWith("Customer Order Card"))
        {
            LayoutOrder(image);

            return;
        }

        if (name == "대화")
        {
            HideLabel(image);
            DrawHud(image, "Speak", 504, 612, TextAnchor.LowerCenter);

            return;
        }

        if (name == "친구노트 해금")
        {
            var panel = image.rectTransform;
            SetBackground(panel, "FriendNote");
            Vector2 size = image.overrideSprite.rect.size * 0.5f;
            panel.sizeDelta = size;
            Fit(panel, (_DESIGN_WIDTH - size.x) * 0.5f, 155f - size.y * 0.5f, size.x, size.y);
            LayoutLabel(panel, "Text", 0, 1, 326, 40, 22, _INK);

            return;
        }

        var manager = CGameManager.Instance;

        if (name == "Fever Clock Card")
        {
            _feverClock = image.rectTransform;
            var status = image.transform.Find("Fever Status").GetComponent<TMP_Text>();
            bool active = manager != null && (manager.CanActivateFever || manager.IsFeverActive);
            bool secondRow = _mobileScale > 1.28f;
            DrawHud(image, active ? "FeverLit" : "FeverBase", secondRow ? 140 : 370, secondRow ? 85 : 12,
                TextAnchor.UpperLeft);
            status.color = _INK;
            image.transform.Find("Fever Gauge").GetComponent<Graphic>().color = _RUST;

            return;
        }

        if (_optionSwitches.TryGetValue(image, out var option))
        {
            bool on = option.toggle.isOn;
            ApplySprite(image, on ? "SwitchOn" : "SwitchOff");
            option.label.rectTransform.anchoredPosition = new Vector2(on ? -14f : 14f, 0f);
            image.color = option.toggle.interactable ? Color.white : new Color32(200, 194, 182, 255);

            return;
        }

        if (_bandSwitches.TryGetValue(image, out var band))
        {
            bool unlocked = CSoundManager.Instance?.IsBandInstrumentUnlocked(band.instrument) == true;
            bool playing = CSoundManager.Instance?.IsBandInstrumentEnabled(band.instrument) == true;
            bool translated = CLocale.Language == "en";
            ApplySprite(image, translated ? "Card" : playing ? band.on : band.off);
            image.color = unlocked ? Color.white : new Color32(232, 224, 205, 255);
            bool locked = !unlocked && !translated;

            if (band.label.enabled != translated) band.label.enabled = translated;
            if (band.icon.activeSelf != translated) band.icon.SetActive(translated);
            if (band.locked.activeSelf != locked) band.locked.SetActive(locked);

            return;
        }

        switch (name)
        {
            case "Quit Panel":
                FitSettingsPanel(image.rectTransform, 520, 286);
                break;
            case "Sound Panel":
                FitSoundPanel(image.rectTransform);
                break;
            case "Opening Tutorial Dialogue":
                LayoutTutorial(image);
                break;
            case "Business Clock Card":
                LayoutClock(image);
                break;
            case "가구 상점":
                DrawHud(image, "Shop", 80, 7, TextAnchor.UpperLeft);
                break;
            case "가구 배치":
                DrawHud(image, "Arrange", 221, 7, TextAnchor.UpperLeft);
                break;
            case "Open Recipe Book":
                if (_drawer != null && _drawer.isActiveAndEnabled)
                    DrawHud(image, "RecipeBtn", 899, 15, TextAnchor.UpperRight);

                else if (manager?.CanManageFurniture == true)
                    DrawHud(image, "Book", 1097, 105, TextAnchor.UpperRight);

                else
                    DrawHud(image, "RecipeBtn", 1098, 106, TextAnchor.UpperRight);

                break;
            case "Open Friend Notebook":
                DrawBookEntry(image, "FriendBook", 1, manager);
                break;
            case "Open Achievement Board":
                DrawBookEntry(image, "StampBook", manager?.IsFriendNotebookUnlocked == true ? 2 : 1, manager);
                break;
            case "Open Upgrades":
                DrawHud(image, "Upgrades", _mobileScale > 1f ? 338 : 350, 627, TextAnchor.LowerCenter);
                break;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            case "Debug Day Twelve":
                int unlockedBooks = (manager?.IsFriendNotebookUnlocked == true ? 1 : 0)
                    + (manager?.IsAchievementBoardUnlocked == true ? 1 : 0);
                Fit(image.rectTransform, 1094, 176 + unlockedBooks * 62, 172, 74, TextAnchor.UpperRight);
                break;
#endif
            case "Balance Badge":
                bool daytime = manager != null && manager.BusinessState != EBusinessState.Closed;
                DrawHud(image, daytime ? "Sunny" : "Balance", 1073, 7, TextAnchor.UpperRight);

                if (_dayLabel == null) break;

                if (UnityEngine.Device.Application.isMobilePlatform)
                    Fit(_dayLabel.rectTransform, 1144, 58, 104, 28, TextAnchor.UpperRight);

                else
                    Fit(_dayLabel.rectTransform, 1127, 70, 114, 30, TextAnchor.UpperRight);

                break;
            case "Start Business":
                bool mobile = UnityEngine.Device.Application.isMobilePlatform;
                bool closed = manager == null || manager.BusinessState == EBusinessState.Closed;

                if (!closed && _otter != null && _otter.IsWorking)
                    DrawHud(image, mobile ? "BrowseCafeTouch" : "BrowseCafe", 499, 611, TextAnchor.LowerCenter);

                else if (closed)
                    DrawHud(image, mobile ? "OpenCafeTouch" : "OpenCafe", 505, 612, TextAnchor.LowerCenter);

                else
                    DrawHud(image, mobile ? "StartBrewingTouch" : "StartBrewing", 505, 612, TextAnchor.LowerCenter);

                break;
            case "Save Slot Switch":
                var slotLabel = image.GetComponentInChildren<TMP_Text>(true);
                ApplySprite(image, "Slot" + ReadSlotNumber(slotLabel.text));
                break;
            case "Install Machines":
                if (_otter != null && !_otter.IsInstallingMachines)
                    DrawHud(image, "Machines", _mobileScale > 1f ? 783 : 771, 627, TextAnchor.LowerCenter);

                else
                {
                    string key = UnityEngine.Device.Application.isMobilePlatform ? "ReturnToHallTouch" : "ReturnToHall";
                    DrawHud(image, key, 499, 611, TextAnchor.LowerCenter);
                }

                break;
        }
    }

    private void RegisterLabel(TextMeshProUGUI label)
    {
        var rect = label.rectTransform;

        if (rect.parent == null || IsPanelChild(rect))
            return;

        string parent = rect.parent.name;

        if (label.name == "Control Caption")
        {
            if (parent == "Hall Movement Guide")
                _movementGuide = rect.parent.GetComponent<Image>();

            else if (parent == "Hall Camera Guide")
                _cameraGuide = rect.parent.GetComponent<Image>();

            return;
        }

        if (parent == "Visuals")
            label.maxVisibleCharacters = 0;

        if (parent == "Business Clock Card")
        {
            label.enableAutoSizing = true;
            label.fontSizeMin = 11;
            label.fontSizeMax = label.name == "Progress" ? 15 : 18;
            label.alignment = TextAlignmentOptions.Left;
        }

        if (label.name == "Day Label")
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
            rect.anchoredPosition = new Vector2(-8, 6);
            rect.sizeDelta = new Vector2(118, 31);
            label.alignment = UnityEngine.Device.Application.isMobilePlatform
                ? TextAlignmentOptions.Midline
                : TextAlignmentOptions.Center;
            label.fontSize = 18;
            label.enableAutoSizing = false;
        }
    }
}
