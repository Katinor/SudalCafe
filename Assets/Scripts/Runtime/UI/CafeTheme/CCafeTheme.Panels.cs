using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CCafeTheme
{
    private static readonly Color _COFFEE = new Color32(76, 40, 24, 255);
    private static readonly Color _RUST = new Color32(175, 70, 29, 255);
    private static readonly Color _HINT = new Color32(125, 80, 53, 255);
    private static readonly Color _MILK = new Color32(255, 248, 218, 255);
    private static readonly Color _MODAL_SHADE = new Color32(69, 33, 16, 184);
    private static readonly Color _PANEL_SHADE = new Color32(74, 38, 21, 162);
    private static readonly Color _STORY_SHADE = new Color32(65, 38, 26, 204);
    private static readonly HashSet<string> _SHEETS = new()
    {
        "Save Slot Panel",
        "Delete Save Confirmation",
        "Furniture Modal",
        "Cafe Upgrades",
        "Daily Menu",
        "Recipe Book",
        "Story Unlock Panel",
        "Dialogue Panel"
    };

    private static bool IsPanelChild(Transform item)
    {
        for (var parent = item.parent; parent != null; parent = parent.parent)
        {
            string name = parent.name;

            if (_SHEETS.Contains(name) || name == "Sound Panel" || name == "Quit Panel")
                return true;
        }

        return false;
    }

    private bool RegisterPanel(Image panel)
    {
        if (!_SHEETS.Contains(panel.name))
            return false;

        _dynamicImages.Add((panel, panel.name));
        var shade = panel.transform.parent.GetComponent<Image>();

        if (shade != null)
        {
            if (panel.name == "Dialogue Panel")
                shade.color = Color.clear;

            else if (panel.name == "Furniture Modal")
                shade.color = _MODAL_SHADE;

            else if (panel.name == "Story Unlock Panel")
                shade.color = _STORY_SHADE;

            else
                shade.color = _PANEL_SHADE;
        }

        return true;
    }

    private static RectTransform LayoutChild(RectTransform panel, string key, float x, float y, float width,
        float height, float scaleX = 1f)
    {
        var rect = (RectTransform)panel.Find(key);

        if (rect == null)
            return null;

        return SetRect(rect, x, y, width, height, scaleX);
    }

    private static RectTransform SetRect(RectTransform rect, float x, float y, float width, float height,
        float scaleX = 1f)
    {
        Vector2 center = Vector2.one * 0.5f;

        if (rect.anchorMin != center)
            rect.anchorMin = center;

        if (rect.anchorMax != center)
            rect.anchorMax = center;

        if (rect.pivot != center)
            rect.pivot = center;

        Vector3 scale = new Vector3(scaleX, 1f, 1f);

        if (rect.localScale != scale)
            rect.localScale = scale;

        Vector2 position = new Vector2(x, -y);
        Vector2 size = new Vector2(width, height);

        if (rect.anchoredPosition != position)
            rect.anchoredPosition = position;

        if (rect.sizeDelta != size)
            rect.sizeDelta = size;

        return rect;
    }

    private static Image LayoutDecoration(RectTransform panel, string id, string art, float x, float y, float width,
        float height, bool back = false, bool keepVisible = false)
    {
        var rect = (RectTransform)panel.Find(id);

        if (rect == null)
        {
            rect = (RectTransform)new GameObject(id, typeof(Image)).transform;
            rect.gameObject.layer = panel.gameObject.layer;
            rect.SetParent(panel, false);

            if (back)
                rect.SetAsFirstSibling();

            rect.GetComponent<Image>().raycastTarget = false;
        }

        SetRect(rect, x, y, width, height);
        var image = rect.GetComponent<Image>();

        if (art != null)
            ApplySprite(image, art);
        else
            ForgetLocaleArt(image);

        image.enabled = art != null || keepVisible;

        return image;
    }

    private static TMP_Text LayoutLabel(RectTransform panel, string id, float x, float y, float width, float height,
        float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Center, float scaleX = 1f)
    {
        var rect = LayoutChild(panel, id, x, y, width, height, scaleX);

        if (rect == null)
        {
            var font = panel.GetComponentInParent<Canvas>().GetComponentInChildren<TMP_Text>(true).font;
            var text = new GameObject(id, typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            text.gameObject.layer = panel.gameObject.layer;
            text.transform.SetParent(panel, false);
            text.font = font;
            text.raycastTarget = false;
            rect = SetRect(text.rectTransform, x, y, width, height, scaleX);
        }

        var label = rect.GetComponent<TMP_Text>();
        label.enableAutoSizing = true;
        label.fontSizeMin = size * 0.73f;
        label.fontSizeMax = size;
        label.fontStyle = FontStyles.Normal;
        label.alignment = align;
        label.color = color;
        label.enableWordWrapping = height > size * 1.85f;

        return label;
    }

    private static void HideText(RectTransform panel, string key)
    {
        var child = panel.Find(key);

        if (child != null)
            child.GetComponent<TMP_Text>().maxVisibleCharacters = 0;
    }

    private static void SetBackground(RectTransform rect, string art)
    {
        var image = rect.GetComponent<Image>();
        ApplySprite(image, art);
        image.color = Color.white;
    }

    private static void LayoutButton(RectTransform parent, string key, string art, float x, float y, float width,
        float height)
    {
        var rect = LayoutChild(parent, key, x, y, width + 16, height + 16);

        if (rect == null)
            return;

        SetBackground(rect, art);
        HideLabel(rect.GetComponent<Image>());

        if (rect.TryGetComponent(out Button button))
        {
            var colors = button.colors;
            colors.disabledColor = key == "Delete Selected Save" ? new Color(1f, 1f, 1f, 0.46f) : Color.white;

            if (!button.colors.Equals(colors))
                button.colors = colors;
        }
    }

    private static void LayoutPanel(Image image, string paper, string tab, float width, float height,
        string close = null, float centerX = 640, float centerY = 360)
    {
        var rect = image.rectTransform;

        if (rect.anchorMin != rect.anchorMax)
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;

        var size = new Vector2(width + 32, height + 32);

        if (rect.sizeDelta != size)
            rect.sizeDelta = size;

        ApplySprite(image, paper);
        Fit(rect, centerX - size.x / 2, centerY - size.y / 2, size.x, size.y);

        if (tab != null)
        {
            // The Korean title art is drawn in the center of a wide transparent sheet.
            // Its English blank tab has no transparent margin, so match the actual visible tab.
            bool compactEnglish = CLocale.Language == "en" && !CanUseLocalePaper(tab) &&
                (tab.StartsWith("Tab") || tab.StartsWith("Detail") || tab.StartsWith("Erase"));
            LayoutDecoration(rect, "Sheet Title", tab, 0, 37.5f - height / 2,
                compactEnglish ? 230 : 468, compactEnglish ? 50 : 103);
        }

        if (close != null)
            LayoutButton(rect, close, "Cross", width / 2 - 46, 42 - height / 2, 38, 38);
    }

    private static bool RefreshPanel(Image image, string name)
    {
        switch (name)
        {
            case "Save Slot Panel":
                LayoutSlots(image);
                break;
            case "Delete Save Confirmation":
                LayoutDeletePrompt(image);
                break;
            case "Furniture Modal":
                LayoutFurniture(image);
                break;
            case "Cafe Upgrades":
                LayoutUpgrades(image);
                break;
            case "Story Unlock Panel":
                LayoutUnlock(image);
                break;
            case "Dialogue Panel":
                LayoutDialogue(image);
                break;
            case "Daily Menu":
                LayoutDrinks(image, true);
                break;
            case "Recipe Book":
                LayoutDrinks(image, false);
                break;
            default:
                return false;
        }

        return true;
    }

    private static void LayoutSlots(Image image)
    {
        var panel = image.rectTransform;
        LayoutPanel(image, "SheetSave", "TabSave", 479, 381);
        HideText(panel, "Heading");
        LayoutLabel(panel, "Save Slot Status", 0, 82, 435, 24, 15, _RUST);
        int selected = 0;

        for (int i = 1; i <= CSaveManager.SlotCount; i++)
        {
            var background = panel.Find("Save Slot " + i).GetComponent<Image>();

            if (background.color == Color.white)
                continue;

            selected = i;
            break;
        }

        if (selected == 0)
            return;

        for (int i = 1; i <= CSaveManager.SlotCount; i++)
        {
            var row = LayoutChild(panel, "Save Slot " + i, 0, -90.5f + 65 * (i - 1), 403, 60);
            var text = row.Find("Label").GetComponent<TMP_Text>();
            string original = text.text;
            text.maxVisibleCharacters = 0;

            SetBackground(row, selected == i ? "SaveLit" : "SaveBase");

            LayoutLabel(row, "Index", -121, 0, 62, 27, 19, _COFFEE).text = string.Format(CLocale.Get("ui.theme.slot_index", "{0}번"), i);
            int separator = original.IndexOf('번');
            if (separator < 0) separator = original.IndexOf((char)('0' + i));
            string currentMarker = CLocale.Get("ui.titlesaveslots.current", " · 현재");
            bool isCurrent = original.Contains("· 현재") || original.Contains(currentMarker);
            string description = original.Substring(separator + 1).Replace("· 현재", "").Replace(currentMarker, "").Trim();
            LayoutLabel(row, "Description", -9, 0, 169, 28, 18, _COFFEE).text = description;
            LayoutLabel(row, "Current", 110, 0, 68, 26, 16, _RUST).text = isCurrent ? CLocale.Get("ui.theme.slot_current", "현재") : "";
        }

        LayoutButton(panel, "Delete Selected Save", "SaveDelete", -142, 123, 113, 45);
        LayoutButton(panel, "Cancel Save Slot", "SaveCancel", -9, 123, 121, 45);
        LayoutButton(panel, "Confirm Save Slot", "SaveAccept", 132.5f, 123, 130, 45);
    }

    private static int ReadSlotNumber(string caption)
    {
        foreach (char ch in caption)
        {
            int slot = ch - '0';
            if (CSaveManager.IsValidSlot(slot)) return slot;
        }
        return 1;
    }

    private static void LayoutDeletePrompt(Image image)
    {
        var panel = image.rectTransform;
        var title = panel.Find("Delete Save Heading").GetComponent<TMP_Text>();
        LayoutPanel(image, "SheetErase", "Erase" + ReadSlotNumber(title.text), 476, 248);
        title.maxVisibleCharacters = 0;
        LayoutLabel(panel, "Delete Save Warning", 0, -15, 432, 41, 18, _COFFEE);
        LayoutButton(panel, "Cancel Delete Save", "EraseNo", -93, 54.5f, 162, 45);
        LayoutButton(panel, "Confirm Delete Save", "EraseYes", 92, 54.5f, 162, 45);
    }

    private sealed class CDialogueText : ITextPreprocessor
    {
        /// <summary>대사가 단어 중간에서 줄바꿈되지 않도록 어절을 묶는다.</summary>
        public string PreprocessText(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.Contains(' ') || text.Contains('<'))
                return text;

            return "<nobr>" + text.Replace(" ", "</nobr> <nobr>") + "</nobr>";
        }
    }

    private static void LayoutDialogue(Image image)
    {
        var panel = image.rectTransform;
        LayoutPanel(image, "SheetTalk", null, 866, 187, null, 640, 579.5f);
        var closeIcon = panel.Find("Close/Close Icon");

        if (closeIcon != null)
            closeIcon.gameObject.SetActive(false);

        var tag = LayoutChild(panel, "Nameplate", -342, -77.5f, 162, 62);
        var who = tag.Find("Speaker").GetComponent<TMP_Text>();
        string speaker = who.text;

        if (IsLocaleText(speaker, "소담") || IsLocaleText(speaker, "보리"))
        {
            SetBackground(tag, IsLocaleText(speaker, "소담") ? "SodamName" : "BoriName");
            who.maxVisibleCharacters = 0;
        }

        else
        {
            if (TryGetGuestColor(speaker, out var color))
            {
                SetBackground(tag, "Tag");
                tag.GetComponent<Image>().color = color;
            }
            else
                SetBackground(tag, "PlainTab");

            LayoutLabel(tag, "Speaker", 0, 0, 136, 34, 21, _INK).maxVisibleCharacters = int.MaxValue;
        }

        var body = LayoutLabel(panel, "Body", -89.5f, 8, 597, 104, 21, _INK, TextAlignmentOptions.Left);
        body.textPreprocessor ??= new CDialogueText();
        body.characterSpacing = -1f;
        body.lineSpacing = 30f;

        var advance = (RectTransform)panel.Find("Advance");
        var label = advance.Find("Label").GetComponent<TMP_Text>();
        string art = IsLocaleText(label.text, "다음 ›") ? "AdvanceLine" : IsLocaleText(label.text, "마치기") ? "EndLine" : "Gold";

        LayoutButton(panel, "Advance", art, 318.5f, 37, 145, 47);

        if (art == "Gold")
            LayoutLabel(advance, "Label", 0, 0, 128, 38, 18, _COFFEE).maxVisibleCharacters = int.MaxValue;

        LayoutButton(panel, "Close", "Cross", 379, -51.5f, 40, 40);
    }

    private static void LayoutUnlock(Image image)
    {
        var panel = image.rectTransform;
        bool storyNotice = IsLocaleText(panel.Find("Title").GetComponent<TMP_Text>().text, "스토리 안내");
        LayoutPanel(image, "SheetUnlock", storyNotice ? "TabStory" : "TabUnlock", 426, 367);
        HideText(panel, "Category");
        LayoutLabel(panel, "Title", 0, -97.5f, 365, 42, 26, _INK).maxVisibleCharacters = storyNotice ? 0 : int.MaxValue;
        var icon = (RectTransform)panel.Find("Unlocked Machine Icon");

        if (icon != null)
            icon.anchoredPosition = new Vector2(0, storyNotice ? 49.5f : 25.5f);

        LayoutLabel(panel, "Description", 0, 62.5f, 352, 74, 18, _COFFEE);
        LayoutButton(panel, "Confirm Story Unlock", "Read", 0, 132.5f, 168, 48);
    }

    private static void FitThumbnail(RectTransform icon, float width, float height)
    {
        if (!icon.TryGetComponent(out RawImage raw) || raw.texture == null)
            return;

        var texture = raw.texture;
        icon.sizeDelta = new Vector2(texture.width, texture.height) * Mathf.Min(width / texture.width,
            height / texture.height);
    }

    private static int VisibleRows(RectTransform root)
    {
        int count = 0;

        foreach (Transform row in root)
        {
            if (row.gameObject.activeSelf && row.name.StartsWith("Row "))
                count++;
        }

        return count;
    }
}
