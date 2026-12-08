using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal static class ArcadeLayout
{
    internal static readonly Color Ink = new Color32(34, 37, 31, 255);
    internal static readonly Color PanelColor = new Color32(40, 47, 40, 248);
    internal static readonly Color Muted = new Color32(102, 90, 73, 255);
    internal static readonly Color White = new Color32(250, 240, 215, 255);
    internal static readonly Color Cyan = ArcadeAircraft.Cyan;
    internal static readonly Color Amber = ArcadeAircraft.Amber;
    internal static readonly Color Red = new Color32(155, 53, 49, 255);

    internal static readonly Color Paper = new Color32(236, 221, 186, 255);
    internal static readonly Color PaperShadow = new Color32(219, 201, 160, 255);
    internal static readonly Color Moss = new Color32(32, 87, 74, 255);
    private static Sprite cutPaper;
    private static TMP_FontAsset displayFont;

    internal static void UseDisplayFont(TMP_Text label)
    {
        if (displayFont == null)
        {
            var font = Resources.Load<Font>("ArcadeArt/LilitaOne-Regular");
            if (font != null) displayFont = TMP_FontAsset.CreateFontAsset(font);
        }
        if (displayFont == null) return;
        label.font = displayFont;
        label.fontStyle = FontStyles.Normal;
    }

    internal static Image PaperSurface(RectTransform rect, Color color, bool intercept = false)
    {
        var image = Surface(rect, color, intercept);
        image.sprite = cutPaper != null ? cutPaper : MakePaper();
        image.type = Image.Type.Sliced;
        return image;
    }

    private static Sprite MakePaper()
    {
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int grain = (x * 11 + y * 13 + x * y) % 9;
            byte shade = (byte)(255 - grain);
            bool clipped = x + y >= 114 || x + y <= 7;
            bool edge = x == 0 || y == 0 || x == size - 1 || y == size - 1 || x + y == 113 || x + y == 8;
            if (edge) shade = 210;
            if (x + y > 105 && !clipped) shade = (byte)Mathf.Min(shade, 227);
            texture.SetPixel(x, y, new Color32(shade, shade, shade, clipped ? (byte)0 : (byte)255));
        }
        texture.Apply(false, true);
        cutPaper = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100, 0,
            SpriteMeshType.FullRect, new Vector4(14, 14, 14, 14));
        return cutPaper;
    }

    internal static RectTransform Rect(Transform parent, string name, Vector2 min, Vector2 max)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.gameObject.layer = parent.gameObject.layer;
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    internal static RectTransform Fill(Transform parent, string name) =>
        Rect(parent, name, Vector2.zero, Vector2.one);

    internal static RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
    {
        var rect = Rect(parent, name, new Vector2(.5f, 1), new Vector2(.5f, 1));
        rect.pivot = new Vector2(.5f, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    internal static Image Surface(RectTransform rect, Color color, bool intercept = false)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = intercept;
        return image;
    }

    internal static TextMeshProUGUI Text(RectTransform rect, string value, float size, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false)
    {
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        text.color = color;
        text.alignment = align;
        text.richText = false;
        text.raycastTarget = false;
        return text;
    }

    internal static Button Action(Transform parent, string title, float x, float y, float width,
        System.Action callback, bool primary = false)
    {
        var rect = Box(parent, title, x, y, width, 48);
        var image = PaperSurface(rect, Color.white, true);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.normalColor = primary ? Moss : new Color32(95, 82, 65, 255);
        colors.highlightedColor = primary ? new Color32(46, 110, 95, 255) : new Color32(118, 98, 73, 255);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = Ink;
        colors.disabledColor = new Color32(123, 116, 98, 255);
        colors.fadeDuration = .09f;
        button.colors = colors;
        var label = Text(Fill(rect, "Label"), title, 22, White, TextAlignmentOptions.Center, true);
        UseDisplayFont(label);
        button.onClick.AddListener(() => callback());
        return button;
    }

    internal static TMP_InputField Input(Transform parent, string label, float y, bool secret)
    {
        Text(Box(parent, label + " label", 0, y, 424, 23), label, 17, Muted);
        var rect = Box(parent, label, 0, y + 29, 424, 48);
        var image = PaperSurface(rect, Color.white, true);
        var field = rect.gameObject.AddComponent<TMP_InputField>();
        field.targetGraphic = image;
        var colors = field.colors;
        colors.normalColor = PaperShadow;
        colors.highlightedColor = new Color32(255, 245, 211, 255);
        colors.selectedColor = colors.highlightedColor;
        field.colors = colors;
        var viewport = Fill(rect, "Input viewport");
        viewport.offsetMin = new Vector2(13, 2);
        viewport.offsetMax = new Vector2(-13, -2);
        viewport.gameObject.AddComponent<RectMask2D>();
        field.textViewport = viewport;
        field.textComponent = Text(Fill(viewport, "Value"), "", 22, Ink);
        field.contentType = secret ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
        field.characterLimit = secret ? 128 : 24;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.customCaretColor = true;
        field.caretColor = Moss;
        return field;
    }
}
