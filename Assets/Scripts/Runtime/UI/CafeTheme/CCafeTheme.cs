using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(29000)]
public sealed partial class CCafeTheme : MonoBehaviour
{
    private const float _DESIGN_WIDTH = 1280f;
    private const float _DESIGN_HEIGHT = 720f;
    private const float _WIDE_ASPECT = 1.6f;
    private const float _TALL_ASPECT = 0.65f;
    private const float _MAX_MOBILE_SCALE = 1.55f;

    [SerializeField] private CCafeOtter _otter;
    [SerializeField, Range(0f, 1f)] private float _titleLiftRatio = 0.6f;
    [SerializeField, Min(0.1f)] private float _landingTime = 0.75f;

    private static float _mobileScale = 1f;
    private static readonly Dictionary<string, Sprite> _sprites = new();
    private static readonly Color _INK = new Color32(69, 35, 21, 255);
    private readonly HashSet<Graphic> _registeredGraphics = new();
    private readonly List<(Image image, string name)> _dynamicImages = new();
    private readonly List<Graphic> _pendingGraphics = new();
    private readonly List<CanvasGroup> _hallActions = new();

    private Canvas[] _canvases;
    private Image _titleLogo;
    private CCafeGuestDialogueUI _guestDialogue;
    private TMP_Text _dayLabel;
    private Image _movementGuide;
    private Image _cameraGuide;
    private Image _startPointer;
    private int _rootCount = -1;

    private static Sprite LoadSprite(string key)
    {
        if (_sprites.TryGetValue(key, out Sprite sprite) && sprite != null)
            return sprite;

        sprite = Resources.Load<Sprite>("Images/CafeUI/" + key);
        _sprites[key] = sprite;

        return sprite;
    }

    private void OnDestroy()
    {
        _sprites.Clear();
        _localeArtImages.Clear();
        _localeArtLabels.Clear();
        ClearLocalePaper();
        _guestColors.Clear();
        _drinksByName = null;
    }

    private static void ApplySprite(Image image, string key, bool reset = true)
    {
        Sprite sprite = LoadSprite(ResolveLocaleArt(image, key));

        if (sprite == null || image.overrideSprite == sprite)
            return;

        image.overrideSprite = sprite;
        image.preserveAspect = false;
        image.type = sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = key == "Order" ? 2.7f : 1.8f;

        if (reset)
            image.color = Color.white;
    }

    private IEnumerator PlayTitlePose()
    {
        if (_otter == null || _titleLiftRatio <= 0f)
            yield break;

        var animator = _otter.GetComponentInChildren<Animator>();

        if (animator == null || animator.transform == _otter.transform)
            yield break;

        Transform model = animator.transform;
        Vector3 rest = model.localPosition;
        float height = _otter.GetWorkPose().position.y - _otter.transform.position.y;
        Vector3 lift = model.parent.InverseTransformVector(Vector3.up * height * _titleLiftRatio);
        model.localPosition = rest + lift;

        while (_titleLogo != null && _titleLogo.gameObject.activeInHierarchy)
            yield return null;

        float elapsed = 0f;

        while (model != null && elapsed < _landingTime)
        {
            elapsed += Time.unscaledDeltaTime;
            model.localPosition = rest + lift * Mathf.SmoothStep(1f, 0f, elapsed / _landingTime);

            yield return null;
        }
    }

    private void LateUpdate()
    {
        RefreshLocaleArtwork();
        if (_canvases == null || _rootCount != gameObject.scene.rootCount)
        {
            _canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _rootCount = gameObject.scene.rootCount;
        }

        foreach (Canvas canvas in _canvases)
        {
            if (canvas == null || canvas.gameObject.scene != gameObject.scene || !canvas.isActiveAndEnabled ||
                canvas.rootCanvas.renderMode == RenderMode.WorldSpace)
                continue;

            var graphics = GraphicRegistry.GetGraphicsForCanvas(canvas);

            for (int i = 0; i < graphics.Count; i++)
            {
                Graphic graphic = graphics[i];

                if (graphic != null && _registeredGraphics.Add(graphic))
                    _pendingGraphics.Add(graphic);
            }
        }

        if (_pendingGraphics.Count > 0)
        {
            _registeredGraphics.RemoveWhere(IsDestroyed);
            PruneLocaleArtwork();
        }

        foreach (Graphic graphic in _pendingGraphics)
        {
            if (graphic is RawImage raw && raw.name == "Whipped Cream")
                _whippedCream = raw;

            else if (graphic is Image image)
                RegisterImage(image);

            else if (graphic is TextMeshProUGUI label)
                RegisterLabel(label);
        }

        _pendingGraphics.Clear();
        bool dialogueOpen = _guestDialogue != null && _guestDialogue.IsOpen;

        foreach (var action in _hallActions)
        {
            if (action == null)
                continue;

            float alpha = dialogueOpen ? 0f : 1f;

            if (action.alpha != alpha)
                action.alpha = alpha;

            if (action.blocksRaycasts == dialogueOpen)
                action.blocksRaycasts = !dialogueOpen;
        }

        UpdateMobileLayout();
        UpdateWorkControls();
        UpdateGuides();

        if (_settingsButton != null)
        {
            bool showingTitle = _titleLogo != null && _titleLogo.gameObject.activeInHierarchy;
            var entry = (RectTransform)_settingsButton.transform.parent.parent;

            if (showingTitle)
            {
                ApplySprite(_settingsButton, "Settings");
                Fit(entry, 16, 14, 144, 73, TextAnchor.UpperLeft);
            }

            else
            {
                bool showFurnitureActions = CGameManager.Instance?.CanManageFurniture == true && !dialogueOpen;
                ApplySprite(_settingsButton, showFurnitureActions ? "Gear" : "GearLabel");

                if (showFurnitureActions)
                    Fit(entry, _mobileScale > 1f ? 8 : 15, 11, 68, 71, TextAnchor.UpperLeft);

                else
                    Fit(entry, _mobileScale > 1f ? 8 : 14, 11, 130, 65, TextAnchor.UpperLeft);
            }
        }

        for (int i = _dynamicImages.Count - 1; i >= 0; i--)
        {
            var (image, name) = _dynamicImages[i];

            if (image == null)
                _dynamicImages.RemoveAt(i);

            else if (image.isActiveAndEnabled)
                Refresh(image, name);
        }
    }

    private void UpdateMobileLayout()
    {
        _mobileScale = 1f;

        if (!UnityEngine.Device.Application.isMobilePlatform)
            return;

        Rect safe = UnityEngine.Device.Screen.safeArea;

        if (safe.width <= 0f || safe.height <= 0f)
            return;

        float aspect = safe.width / safe.height;
        float amount = Mathf.InverseLerp(_WIDE_ASPECT, _TALL_ASPECT, aspect);
        _mobileScale = Mathf.Lerp(1f, _MAX_MOBILE_SCALE, amount);

        if (_titleLogo == null || !_titleLogo.isActiveAndEnabled)
            return;

        var logo = _titleLogo.rectTransform;
        var parent = (RectTransform)logo.parent;
        float margin = parent.rect.width * (1f - logo.anchorMax.x);
        float offset = Mathf.Min(0f, margin - logo.rect.width * 0.5f - 16f);
        logo.anchoredPosition = new Vector2(offset, logo.anchoredPosition.y);
    }

    private static bool IsDestroyed(Graphic graphic) => graphic == null;

    private static void HideLabel(Image image)
    {
        var label = image.GetComponentInChildren<TMP_Text>(true);

        if (label != null && label.name != LocaleArtLabel)
            label.maxVisibleCharacters = 0;
    }

    private static void SetLabelledButton(Image image, string key)
    {
        ApplySprite(image, key);
        HideLabel(image);
    }

    private void RegisterImage(Image image)
    {
        if (IsPanelChild(image.transform))
            return;

        if (RegisterPanel(image))
        {
            if (image.name == "Dialogue Panel")
                _guestDialogue = image.transform.root.GetComponentInChildren<CCafeGuestDialogueUI>(true);

            return;
        }

        string name = image.name;

        if (name is "Start Business" or "Install Machines" or "Open Upgrades" or "가구 상점" or "가구 배치")
        {
            if (!image.TryGetComponent(out CanvasGroup _))
                _hallActions.Add(image.gameObject.AddComponent<CanvasGroup>());
        }

        RectTransform rect = image.rectTransform;
        string parent = rect.parent == null ? "" : rect.parent.name;

        if (parent == "Actions" && (name is "Sell" or "Cancel" or "Upgrade"))
        {
            _dynamicImages.Add((image, name));

            return;
        }

        if (name == "Feedback" && image.transform.root.name.StartsWith("MachineManageMenu"))
        {
            ApplySprite(image, "Button");

            return;
        }

        if (name.StartsWith("Drink Slot ") || name.StartsWith("Customer Order Card"))
        {
            _dynamicImages.Add((image, name));

            return;
        }

        switch (name)
        {
            case "Machine Cards":
                RegisterMachineCards(image);

                return;
            case "Machines Tab":
                _drawerButton = image;
                HideLabel(image);

                return;
            case "Title Logo":
                _titleLogo = image;
                StartCoroutine(PlayTitlePose());
                ApplySprite(image, "Logo");
                rect.sizeDelta = new Vector2(594, 358);

                return;
            case "Start Button":
                SetLabelledButton(image, "Start");
                rect.sizeDelta = new Vector2(399, 122);

                return;
            case "Save Slot Switch":
                rect.sizeDelta = new Vector2(339, 94);
                rect.anchoredPosition += Vector2.down * 32;
                HideLabel(image);
                _dynamicImages.Add((image, name));

                return;
            case "Button Background":
                if (parent == "Visuals")
                    _settingsButton = image;

                return;
            case "Gear Graphic":
                image.enabled = false;

                return;
            case "Reset Cup":
                var outline = image.GetComponent<UnityEngine.UI.Outline>();

                if (outline != null)
                    outline.enabled = false;

                ApplySprite(image, "Button");
                LayoutLabel(rect, "Reset Label", 0, 0, 96, 44, 22, _INK);

                return;
            case "Start Business":
                var edge = image.GetComponent<UnityEngine.UI.Shadow>();

                if (edge != null)
                    edge.enabled = false;

                var button = image.GetComponent<Button>();

                if (button != null)
                    button.colors = ColorBlock.defaultColorBlock;

                HideText(rect, "Start Label");
                _dynamicImages.Add((image, name));

                return;
            case "F Keycap":
                image.enabled = false;
                HideLabel(image);

                return;
            case "Cafe Icon":
                image.enabled = false;

                return;
            case "Movement" when parent == "Hall Sticks":
                LayoutMoveStick(image);

                return;
            case "Hall Movement Guide":
            case "Hall Camera Guide":
                if (UnityEngine.Device.Application.isMobilePlatform)
                    ApplySprite(image, "Button");

                return;
            case "Control Diagram":
            case "Drag Hand":
                return;
            case "가구 상점":
            case "가구 배치":
                // Text is already printed into the themed art. Disable the old label even after re-enabling the HUD.
                var furnitureLabel = image.GetComponentInChildren<TMP_Text>(true);
                if (furnitureLabel != null) furnitureLabel.enabled = false;
                _dynamicImages.Add((image, name));
                return;
            case "Open Friend Notebook":
            case "Open Achievement Board":
            case "Install Machines":
            case "Open Recipe Book":
            case "Open Upgrades":
                HideLabel(image);
                _dynamicImages.Add((image, name));

                return;
            case "Furniture Toolbar":
            case "Placement Hint Background":
            case "축음기":
            case "축음기  [F]":
            case "대화":
            case "친구노트 해금":
            case "Fever Clock Card":
            case "Business Clock Card":
            case "Opening Tutorial Dialogue":
                _dynamicImages.Add((image, name));

                return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            case "Debug Day Twelve":
                ApplySprite(image, "Button");
                rect.sizeDelta = new Vector2(172, 74);
                LayoutLabel(rect, "Label", 0, 0, 148, 48, 16, _COFFEE);
                _dynamicImages.Add((image, name));

                return;
#endif
            case "Balance Badge":
                var day = rect.parent.Find("Current Day");

                if (day != null)
                {
                    _dayLabel = day.GetComponentInChildren<TMP_Text>(true);
                    rect.SetSiblingIndex(day.GetSiblingIndex());
                }

                _dynamicImages.Add((image, name));
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, rect.sizeDelta.x * 101 / 192);
                var coin = rect.Find("Coin");

                if (coin != null)
                    coin.GetComponent<Image>().enabled = false;

                var amount = rect.Find("Balance Amount") as RectTransform;

                if (amount != null)
                {
                    amount.anchorMin = amount.anchorMax = amount.pivot = Vector2.one * 0.5f;
                    amount.sizeDelta = new Vector2(rect.rect.width * 0.59f, rect.rect.height * 0.4f);
                    amount.anchoredPosition = new Vector2(rect.rect.width * 0.074f, rect.rect.height * 0.08f);
                    var text = amount.GetComponent<TMP_Text>();
                    text.alignment = TextAlignmentOptions.Center;
                    text.enableAutoSizing = true;
                    text.fontSizeMin = 13f;
                    text.fontSizeMax = 19f;
                    text.fontStyle = FontStyles.Normal;
                    text.characterSpacing = -1;
                }

                return;
            case "Current Day":
                image.color = Color.clear;

                return;
            case "Handle":
                if (image.sprite != null)
                    ApplySprite(image, "Drop");

                return;
            case "Close":
            case "Close Upgrades":
            case "Close Recipe Book":
                SetLabelledButton(image, "Close");

                if (rect.Find("Close Icon") is Transform close)
                    close.GetComponent<Image>().enabled = false;

                return;
            case "Close Graphic":
                ApplySprite(image, "Close");

                return;
            case "Quit Confirmation":
            case "Audio Settings Modal":
                image.color = _MODAL_SHADE;

                return;
            case "Sound Panel":
                _dynamicImages.Add((image, name));
                LayoutSettings(rect);

                return;
            case "Quit Panel":
                _dynamicImages.Add((image, name));
                LayoutQuitPanel(rect);

                return;
        }

        if (image.sprite != null && image.sprite.name.Contains("OrderSpeechBubble"))
        {
            ApplySprite(image, "Order");

            return;
        }

        if (name.StartsWith("Row ") || name.StartsWith("Upgrade ") || name.StartsWith("Buy Machine ") ||
            name.EndsWith("Machine Card") || rect.Find("Recipe Ingredients") != null)
        {
            if (!name.EndsWith("Overlay"))
                ApplySprite(image, rect.rect.height > 75 ? "Card" : "Row", false);

            return;
        }

        if (name.StartsWith("Tab ") || name.StartsWith("Category tab ") || name.StartsWith("Control "))
        {
            ApplySprite(image, "Button", false);

            return;
        }

        if (image.sprite == null)
            return;

        string art = image.sprite.name;

        if (art == "Panel" || art == "ButtonBackground" || art == "GuestDialogueSurface")
        {
            ApplySprite(image, rect.rect.height > 150 ? "Paper" : "Button", false);
        }
    }

    private static void Fit(RectTransform rect, float x, float y, float width, float height,
        TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        var size = rect.rect.size;
        var parent = rect.parent.lossyScale;

        if (size.x <= 0f || size.y <= 0f || parent.x <= 0f || parent.y <= 0f)
            return;

        Rect screen = UnityEngine.Device.Screen.safeArea;
        float unit = Mathf.Min(screen.width / _DESIGN_WIDTH, screen.height / _DESIGN_HEIGHT);

        if (unit <= 0f)
            return;

        if (_mobileScale > 1f)
        {
            unit *= _mobileScale;

            if (anchor == TextAnchor.MiddleCenter)
                unit = Mathf.Min(unit, screen.width / (width + 32f));
        }

        Vector2 center = screen.center;
        float halfWidth = _DESIGN_WIDTH * unit * 0.5f;
        float halfHeight = _DESIGN_HEIGHT * unit * 0.5f;

        if (anchor == TextAnchor.UpperLeft)
            center.x = screen.xMin + halfWidth;

        else if (anchor == TextAnchor.UpperRight || anchor == TextAnchor.MiddleRight)
            center.x = screen.xMax - halfWidth;

        if (anchor == TextAnchor.UpperLeft || anchor == TextAnchor.UpperRight || anchor == TextAnchor.UpperCenter)
            center.y = screen.yMax - halfHeight;

        else if (anchor == TextAnchor.LowerCenter)
            center.y = screen.yMin + halfHeight;

        var scale = new Vector3(width * unit / (size.x * parent.x), height * unit / (size.y * parent.y), 1f);

        if (rect.localScale != scale)
            rect.localScale = scale;

        var target = new Vector3(center.x + (x - _DESIGN_WIDTH * 0.5f + width * rect.pivot.x) * unit,
            center.y + (_DESIGN_HEIGHT * 0.5f - y - height * (1f - rect.pivot.y)) * unit, rect.position.z);

        if ((rect.position - target).sqrMagnitude > 0.001f)
            rect.position = target;
    }
}
