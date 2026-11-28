using UnityEngine;
using UnityEngine.UI;

/// <summary>세 대시보드 화면이 공유하는 Light / Teal / Sand 스타일과 uGUI 구성 요소.</summary>
public static class DashUi
{
    public static readonly Color Bg = new Color32(249, 249, 248, 255);
    public static readonly Color Panel = Color.white;
    public static readonly Color Line = new Color32(218, 217, 214, 255);
    public static readonly Color ControlLine = new Color32(188, 187, 181, 255);
    public static readonly Color Surface = new Color32(241, 240, 239, 255);
    public static readonly Color Ink = new Color32(33, 32, 28, 255);
    public static readonly Color Sub = new Color32(99, 99, 94, 255);
    public static readonly Color Accent = new Color32(0, 125, 108, 255);
    public static readonly Color Selected = new Color32(224, 248, 243, 255);
    public static readonly Color SelectedLine = new Color32(131, 205, 193, 255);
    public static readonly Color AccentInk = new Color32(13, 61, 56, 255);
    public static readonly Color Warn = new Color32(148, 84, 26, 255);

    public const float PageMargin = 48f;
    public const int PageTitleSize = 42;
    public const int SectionTitleSize = 27;
    static Font regular, semiBold;
    static Sprite rounded;
    static TMPro.TMP_FontAsset dropdownFont;

    public static Font Font => regular != null ? regular : regular = Resources.Load<Font>("DashboardFonts/Pretendard-Regular");
    public static Font SemiBold => semiBold != null ? semiBold : semiBold = Resources.Load<Font>("DashboardFonts/Pretendard-SemiBold");
    public static TMPro.TMP_FontAsset DropdownFont => dropdownFont != null
        ? dropdownFont : dropdownFont = TMPro.TMP_FontAsset.CreateFontAsset(Font);

    public static void SetFont(Text text, bool emphasis)
    {
        text.font = emphasis ? SemiBold : Font;
        text.fontStyle = FontStyle.Normal;
    }

    public static RectTransform Page(Transform parent, string name)
    {
        var image = Box(parent, name, Vector2.zero, Vector2.one, Bg);
        image.raycastTarget = true;
        return image.rectTransform;
    }

    public static RectTransform PageHeading(RectTransform page, string title)
    {
        var band = Rect(page, "PageHeading", Vector2.up, Vector2.one, new Vector2(PageMargin, -96f), new Vector2(-PageMargin, -22f));
        Label(band, "Title", title, PageTitleSize, Vector2.zero, new Vector2(0.58f, 1f),
            TextAnchor.MiddleLeft, Ink, FontStyle.Bold, new Vector2(0f, 4f), Vector2.zero);
        Box(band, "Rule", Vector2.zero, Vector2.right, Line, Vector2.zero, Vector2.up);
        return band;
    }

    public static RectTransform Rect(Transform parent, string name, Vector2 amin, Vector2 amax, Vector2 omin = default, Vector2 omax = default)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = amin; rt.anchorMax = amax; rt.offsetMin = omin; rt.offsetMax = omax;
        return rt;
    }

    public static Image Box(Transform parent, string name, Vector2 amin, Vector2 amax, Color c, Vector2 omin = default, Vector2 omax = default, bool outline = false)
    {
        var rt = Rect(parent, name, amin, amax, omin, omax);
        var img = rt.gameObject.AddComponent<Image>(); img.color = c; img.raycastTarget = false;
        if (outline) Frame(img, c, Line);
        return img;
    }

    public static Text Label(Transform parent, string name, string text, int size, Vector2 amin, Vector2 amax, TextAnchor align = TextAnchor.MiddleLeft, Color? color = null, FontStyle style = FontStyle.Normal, Vector2 omin = default, Vector2 omax = default)
    {
        var rt = Rect(parent, name, amin, amax, omin, omax);
        var t = rt.gameObject.AddComponent<Text>();
        SetFont(t, style == FontStyle.Bold);
        t.fontSize = size; t.text = text; t.alignment = align; t.color = color ?? Ink;
        t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true; t.resizeTextMinSize = Mathf.Max(10, size - 8); t.resizeTextMaxSize = size;
        return t;
    }

    public static RawImage Raw(Transform parent, string name, Vector2 amin, Vector2 amax, Vector2 omin = default, Vector2 omax = default)
    {
        var rt = Rect(parent, name, amin, amax, omin, omax);
        var r = rt.gameObject.AddComponent<RawImage>(); r.raycastTarget = false; return r;
    }

    public static Button Button(Transform parent, string name, string text, int size, Vector2 amin, Vector2 amax, UnityEngine.Events.UnityAction onClick, Vector2 omin = default, Vector2 omax = default, bool primary = false)
    {
        var img = Box(parent, name, amin, amax, Panel, omin, omax);
        img.raycastTarget = true;
        var b = img.gameObject.AddComponent<UnityEngine.UI.Button>(); b.targetGraphic = img;
        if (onClick != null) b.onClick.AddListener(onClick);
        Label(img.transform, "Label", text, size, Vector2.zero, Vector2.one, TextAnchor.MiddleCenter, Ink,
            FontStyle.Bold, new Vector2(6f, 0f), new Vector2(-6f, 0f));
        StyleButton(b, primary);
        return b;
    }

    public static void StyleButton(Button button, bool primary = false)
    {
        if (button.targetGraphic is Image image)
            Frame(image, primary ? Accent : Panel, primary ? Accent : ControlLine);
        SetInteractionTint(button);
        var text = button.GetComponentInChildren<Text>(true);
        if (text == null) return;
        SetFont(text, true);
        text.color = primary ? Color.white : Ink;
    }

    public static void SetChip(Image img, bool active)
    {
        if (img == null) return;
        img.color = active ? Selected : Panel;
        var edge = img.GetComponent<Outline>();
        if (edge != null) edge.effectColor = active ? SelectedLine : ControlLine;
        var text = img.GetComponentInChildren<Text>(true);
        if (text != null) text.color = active ? AccentInk : Ink;
    }

    public static InputField Input(Transform parent, string name, string value, int size, Vector2 amin, Vector2 amax, UnityEngine.Events.UnityAction<string> onEnd, Vector2 omin = default, Vector2 omax = default)
    {
        var img = Box(parent, name, amin, amax, Panel, omin, omax);
        img.raycastTarget = true;
        var t = Label(img.transform, "Text", value, size, Vector2.zero, Vector2.one, TextAnchor.MiddleLeft, Ink, FontStyle.Normal, new Vector2(12, 0), new Vector2(-12, 0));
        t.resizeTextForBestFit = false; t.supportRichText = false;
        var f = img.gameObject.AddComponent<InputField>();
        f.textComponent = t; f.targetGraphic = img; f.contentType = InputField.ContentType.IntegerNumber; f.text = value;
        Frame(img, Panel, ControlLine);
        SetInteractionTint(f);
        f.customCaretColor = true;
        f.caretColor = Ink;
        f.selectionColor = SelectedLine;
        if (onEnd != null) f.onEndEdit.AddListener(onEnd);
        return f;
    }

    public static void Frame(Image image, Color surface, Color border)
    {
        if (rounded == null) {
            const int size = 24;
            const float radius = 6f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) {
                name = "Dashboard rounded corner", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) {
                    float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - radius));
                    float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - radius));
                    byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy)));
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            rounded = Sprite.Create(texture, new UnityEngine.Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, new Vector4(7f, 7f, 7f, 7f));
            rounded.hideFlags = HideFlags.HideAndDontSave;
        }
        image.sprite = rounded;
        image.overrideSprite = null;
        image.type = Image.Type.Sliced;
        image.color = surface;
        var edge = image.GetComponent<Outline>() ?? image.gameObject.AddComponent<Outline>();
        edge.effectColor = border;
        // Keep at least one physical pixel at the dashboard's 1024 px inspection width.
        edge.effectDistance = new Vector2(2f, -2f);
    }

    public static void SetInteractionTint(Selectable control)
    {
        var colors = control.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.94f, 0.94f, 0.94f);
        colors.selectedColor = new Color(0.94f, 0.94f, 0.94f);
        colors.pressedColor = new Color(0.86f, 0.86f, 0.86f);
        colors.disabledColor = new Color(0.95f, 0.95f, 0.95f, 0.58f);
        colors.colorMultiplier = 1f;
        control.transition = Selectable.Transition.ColorTint;
        control.colors = colors;
    }

    public static string F(double v, string fmt = "F3") => double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString(fmt);
    public static string Pct(double v, string fmt = "F1") => double.IsNaN(v) ? "-" : (v * 100.0).ToString(fmt) + "%";
}
