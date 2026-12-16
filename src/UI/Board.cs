// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime;
using ShiftAtMidnight.VRMAvatarMod.Models;
using ShiftAtMidnight.VRMAvatarMod.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Text = UnityEngine.UI.Text;

namespace ShiftAtMidnight.VRMAvatarMod.UI;

internal sealed class Board : IDisposable
{
    public static readonly Color Ink = Rgb(0x101c20), Panel = Rgb(0x19292e), Tile = Rgb(0x22383c),
        Active = Rgb(0x315458), Hover = Rgb(0x386064), Line = Rgb(0x375053),
        Cream = Rgb(0xf8f1df), Muted = Rgb(0xb0c5c2), Gold = Rgb(0xffb35a), Mint = Rgb(0x87e0c4),
        Red = Rgb(0xffaa94);
    private static Color Rgb(int rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
    private static readonly Vector2 RefSize = new(1200, 720);
    private readonly List<(Rect Rect, Image Face, Color Normal, Color Hot, Action Click)> hits = new();
    private readonly Dictionary<string, Texture2D> images = new();
    private readonly GameObject canvas;
    private readonly RectTransform panel;
    private readonly Font font;
    private readonly int width, height;
    public bool Alive => canvas;

    public Board(int width, int height, bool modal)
    {
        this.width = width;
        this.height = height;
        canvas = new GameObject(ModInfo.Title + " · Wardrobe", Il2CppType.Of<RectTransform>());
        try
        {
            Object.DontDestroyOnLoad(canvas);
            var c = canvas.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 32000;
            var scaler = canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = RefSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            canvas.AddComponent<GraphicRaycaster>();
            var p = new GameObject("Board", Il2CppType.Of<RectTransform>()).GetComponent<RectTransform>();
            panel = p;
            p.SetParent(canvas.transform, false);
            p.sizeDelta = new Vector2(width, height);
            p.anchoredPosition = Vector2.zero;
            var stock = Resources.GetBuiltinResource(Il2CppType.Of<Font>(), "LegacyRuntime.ttf").Cast<Font>();
            font = Object.Instantiate(stock);
            font.fontNames = new[] { "Microsoft YaHei UI", "Microsoft JhengHei UI", "Yu Gothic UI", "Meiryo", "Segoe UI", "Arial" };
            if (modal)
            {
                var glass = Element("Backdrop", 0, 0, width, height);
                glass.anchorMin = new Vector2(0, 0);
                glass.anchorMax = new Vector2(1, 1);
                glass.pivot = new Vector2(.5f, .5f);
                glass.anchoredPosition = Vector2.zero;
                glass.sizeDelta = new Vector2(Screen.width / c.scaleFactor, Screen.height / c.scaleFactor);
                glass.gameObject.AddComponent<Image>().color = new Color(0.015f, 0.03f, 0.045f, .78f);
            }
        }
        catch { Dispose(); throw; }
    }

    private RectTransform Element(string name, float x, float y, float w, float h)
    {
        var t = new GameObject(name, Il2CppType.Of<RectTransform>()).GetComponent<RectTransform>();
        t.SetParent(panel, false);
        var corner = new Vector2(0, 1);
        t.anchorMin = corner;
        t.anchorMax = corner;
        t.pivot = corner;
        t.sizeDelta = new Vector2(w, h);
        t.anchoredPosition = new Vector2(x, -y);
        return t;
    }

    public Image Box(float x, float y, float w, float h, Color color)
    {
        var graphic = Element("Surface", x, y, w, h).gameObject.AddComponent<Image>();
        graphic.raycastTarget = false;
        graphic.color = color;
        return graphic;
    }

    public void Label(string value, float x, float y, float w, float h, int size, Color color,
        TextAnchor align = TextAnchor.MiddleLeft, bool bold = false, bool multiline = false)
    {
        var label = Element("Text", x, y, w, h).gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        label.alignment = align;
        label.raycastTarget = false;
        label.supportRichText = false;
        label.color = color;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = Math.Min(size, 12);
        label.resizeTextMaxSize = size;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.text = multiline ? Clean(value, 320, true) : Fit(value, w, label.resizeTextMinSize, bold);
    }

    private static string Clean(string value, int max, bool multiline = false)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return new string(value.Take(max).Select(c =>
            (char.IsControl(c) && !(multiline && c == '\n')) || c is >= '\u202a' and <= '\u202e' ? ' ' : c).ToArray());
    }

    private static string Fit(string input, float w, int size, bool bold)
    {
        string text = Clean(input, 128);
        float length = 0;
        for (int i = 0; i < text.Length; i++)
        {
            length += size * (text[i] >= 0x3000 ? 1.02f : char.IsUpper(text[i]) ? .70f : bold ? .59f : .53f);
            if (length > w - 3)
            {
                int cut = Math.Max(0, i - 2);
                if (cut > 0 && char.IsHighSurrogate(text[cut - 1])) cut--;
                return text[..cut] + "…";
            }
        }
        return text;
    }

    public void Button(string label, float x, float y, float w, float h, Action click, bool accent = false)
    {
        Hit(x, y, w, h, click, accent ? Gold : Tile, accent ? Cream : Hover);
        Label(label, x + 5, y, w - 10, h, 16, accent ? Ink : Cream, TextAnchor.MiddleCenter, true);
    }

    public void Hit(float x, float y, float w, float h, Action click, Color normal, Color hot)
    {
        var image = Box(x, y, w, h, normal);
        image.raycastTarget = true;
        hits.Add((new Rect(x, y, w, h), image, normal, hot, click));
    }

    public void Portrait(Entry entry, float x, float y, float size, string symbol)
    {
        Texture2D texture = null;
        if (entry?.Info.Portrait != null && !images.TryGetValue(entry.ModelId, out texture))
        {
            try { texture = ModelAssets.MakeTexture(entry.Info.Portrait); }
            catch (Exception e) { Plugin.Logger.LogWarning($"Thumbnail {entry.ModelId}: {e.Message}"); }
            images.Add(entry.ModelId, texture);
        }
        if (!texture)
        {
            Box(x, y, size, size, Active);
            Label(symbol, x, y, size, size, (int)(size * .34f), Cream, TextAnchor.MiddleCenter, true);
            return;
        }
        var picture = Element("Model portrait", x, y, size, size).gameObject.AddComponent<RawImage>();
        float ratio = size / Math.Max(texture.width, texture.height);
        picture.rectTransform.sizeDelta = new Vector2(texture.width * ratio, texture.height * ratio);
        picture.rectTransform.anchoredPosition += new Vector2((size - texture.width * ratio) / 2, (texture.height * ratio - size) / 2);
        picture.texture = texture;
        picture.raycastTarget = false;
    }

    public void Poll()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        float scale = Mathf.Min(Screen.width / RefSize.x, Screen.height / RefSize.y);
        if (scale <= 0) return;
        var pos = mouse.position.ReadValue();
        var point = new Vector2((pos.x - Screen.width * .5f) / scale + width * .5f,
                                (Screen.height * .5f - pos.y) / scale + height * .5f);
        foreach (var hit in hits)
        {
            bool inside = hit.Rect.Contains(point);
            hit.Face.color = inside ? hit.Hot : hit.Normal;
            if (inside && mouse.leftButton.wasPressedThisFrame)
            {
                hit.Click();
                return;
            }
        }
    }

    public void Dispose()
    {
        if (canvas) { canvas.SetActive(false); Object.Destroy(canvas); }
        foreach (var texture in images.Values) if (texture) Object.Destroy(texture);
        if (font) Object.Destroy(font);
    }
}
