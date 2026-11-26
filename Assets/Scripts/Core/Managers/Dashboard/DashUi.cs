using UnityEngine;
using UnityEngine.UI;

/// <summary>대시보드 화면을 코드로 배치할 때 쓰는 작은 도우미(uGUI, 앵커 비율 기준)</summary>
public static class DashUi
{
    public static readonly Color Bg = new Color(0.965f, 0.961f, 0.945f, 1f);
    public static readonly Color Panel = Color.white;
    public static readonly Color Line = new Color(0.80f, 0.79f, 0.76f, 1f);
    public static readonly Color Ink = new Color(0.08f, 0.08f, 0.08f, 1f);
    public static readonly Color Sub = new Color(0.33f, 0.33f, 0.33f, 1f);
    public static readonly Color Dark = new Color(0.10f, 0.10f, 0.10f, 1f);
    public static readonly Color Accent = new Color(0.09f, 0.37f, 0.64f, 1f);
    public static readonly Color Good = new Color(0.16f, 0.55f, 0.25f, 1f);
    public static readonly Color Warn = new Color(0.75f, 0.42f, 0.05f, 1f);

    static Font font;
    public static Font Font
    {
        get
        {
            if (font != null) return font;
            // 기존 대시보드 글꼴(한글 포함)을 그대로 씀
            foreach (var t in Resources.FindObjectsOfTypeAll<Text>())
                if (t != null && t.font != null && t.gameObject.scene.IsValid() && t.font.name != "LegacyRuntime") { font = t.font; break; }
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font;
        }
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
        if (outline) { var o = rt.gameObject.AddComponent<Outline>(); o.effectColor = Line; o.effectDistance = new Vector2(1f, -1f); }
        return img;
    }

    public static Text Label(Transform parent, string name, string text, int size, Vector2 amin, Vector2 amax, TextAnchor align = TextAnchor.MiddleLeft, Color? color = null, FontStyle style = FontStyle.Normal, Vector2 omin = default, Vector2 omax = default)
    {
        var rt = Rect(parent, name, amin, amax, omin, omax);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = Font; t.fontSize = size; t.text = text; t.alignment = align; t.color = color ?? Ink; t.fontStyle = style;
        t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true; t.resizeTextMinSize = Mathf.Max(10, size - 8); t.resizeTextMaxSize = size;
        return t;
    }

    public static RawImage Raw(Transform parent, string name, Vector2 amin, Vector2 amax, Vector2 omin = default, Vector2 omax = default)
    {
        var rt = Rect(parent, name, amin, amax, omin, omax);
        var r = rt.gameObject.AddComponent<RawImage>(); r.raycastTarget = false; return r;
    }

    public static Button Button(Transform parent, string name, string text, int size, Vector2 amin, Vector2 amax, UnityEngine.Events.UnityAction onClick, Vector2 omin = default, Vector2 omax = default, bool dark = false)
    {
        var img = Box(parent, name, amin, amax, dark ? Dark : Panel, omin, omax, true);
        img.raycastTarget = true;
        var b = img.gameObject.AddComponent<UnityEngine.UI.Button>(); b.targetGraphic = img;
        if (onClick != null) b.onClick.AddListener(onClick);
        Label(img.transform, "Label", text, size, Vector2.zero, Vector2.one, TextAnchor.MiddleCenter, dark ? Color.white : Ink);
        return b;
    }

    public static void SetChip(Image img, bool active)
    {
        if (img == null) return;
        img.color = active ? Dark : Panel;
        var t = img.GetComponentInChildren<Text>(true); if (t != null) t.color = active ? Color.white : Ink;
    }

    public static InputField Input(Transform parent, string name, string value, int size, Vector2 amin, Vector2 amax, UnityEngine.Events.UnityAction<string> onEnd, Vector2 omin = default, Vector2 omax = default)
    {
        var img = Box(parent, name, amin, amax, Panel, omin, omax, true);
        img.raycastTarget = true;
        var t = Label(img.transform, "Text", value, size, Vector2.zero, Vector2.one, TextAnchor.MiddleCenter, Ink, FontStyle.Normal, new Vector2(6, 0), new Vector2(-6, 0));
        t.resizeTextForBestFit = false; t.supportRichText = false;
        var f = img.gameObject.AddComponent<InputField>();
        f.textComponent = t; f.targetGraphic = img; f.contentType = InputField.ContentType.IntegerNumber; f.text = value;
        if (onEnd != null) f.onEndEdit.AddListener(onEnd);
        return f;
    }

    public static string F(double v, string fmt = "F3") => double.IsNaN(v) || double.IsInfinity(v) ? "-" : v.ToString(fmt);
    public static string Pct(double v, string fmt = "F1") => double.IsNaN(v) ? "-" : (v * 100.0).ToString(fmt) + "%";
}
