using DooDesch.Localization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.UI;
using Il2CppTMPro;
using UnityEngine.Rendering;
using UnityEngine.UI;
using CanvasScaler = UnityEngine.UI.CanvasScaler;
using WhiteChristmas.Gifts;

namespace WhiteChristmas.Tree;

/// <summary>The card that lies in some gifts, held up to the eyes until the player puts it away.</summary>
internal static class Note
{
    private const string Blocker = "WhiteChristmas note";
    private const float Rise = 0.45f, LeastSeconds = 0.6f;
    internal const float Wide = 760f, High = 860f;
    private const float Column = 570f;

    private static GameObject? _root;
    private static RectTransform? _card;
    private static CanvasGroup? _group;
    private static Sprite? _paper;
    private static readonly Queue<(string From, float At)> Waiting = new();
    private static float _openedAt = -1f, _closedAt = -1f;
    private static bool _blocks;

    /// <summary>Shows the card of a person after a while, once the lid is off.</summary>
    internal static void Show(string from, float delay)
    {
        if (Friends.Card(from).Length == 0) { Core.Log.Warning($"gifts: there is no card of '{from}'"); return; }
        Waiting.Enqueue((from, Time.unscaledTime + delay));
    }

    internal static void Tick()
    {
        if (_root == null)
        {
            if (Waiting.Count > 0 && Time.unscaledTime >= Waiting.Peek().At) Open(Waiting.Dequeue().From);
            return;
        }
        float t = Time.unscaledTime - _openedAt, up = Mathf.Clamp01(t / Rise), ease = 1f - Mathf.Pow(1f - up, 3f);
        if (_closedAt >= 0f)
        {
            float down = Mathf.Clamp01((Time.unscaledTime - _closedAt) / 0.2f);
            ease *= 1f - down;
            if (down >= 1f) { Remove(); return; }
        }
        _group!.alpha = ease;
        _card!.anchoredPosition = new Vector2(0f, Mathf.Lerp(-420f, 0f, ease));
        _card.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(9f, -1.8f, ease));
        bool away = Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape);
        if (_closedAt < 0f && t > LeastSeconds && away)
        {
            _closedAt = Time.unscaledTime;
            Sounds.Play("rustle", null, 0.5f, 1.2f);
        }
    }

    private static void Open(string from)
    {
        if (!Singleton<HUD>.InstanceExists) { Core.Log.Warning($"gifts: no HUD, the card of {from} cannot be shown"); return; }
        _root = new GameObject("WhiteChristmas note");
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 300;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        _group = _root.AddComponent<CanvasGroup>();
        _group.alpha = 0f;

        var shade = Picture(_root.transform, "shade", new Color(0.01f, 0.02f, 0.05f, 0.6f));
        shade.anchorMin = Vector2.zero;
        shade.anchorMax = Vector2.one;
        shade.sizeDelta = Vector2.zero;
        _card = Picture(_root.transform, "card", Color.white, _paper != null ? _paper : _paper = Paper());
        _card.sizeDelta = new Vector2(Wide, High);
        foreach (var line in Lines(from))
        {
            var rect = new GameObject(line.Name).AddComponent<RectTransform>();
            rect.SetParent(_card, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -line.Top);
            Write(rect.gameObject.AddComponent<TextMeshProUGUI>(), line, 1f);
            rect.GetComponent<TextMeshProUGUI>().raycastTarget = false;
        }

        _openedAt = Time.unscaledTime;
        _closedAt = -1f;
        if (PlayerSingleton<PlayerCamera>.InstanceExists)
        {
            PlayerSingleton<PlayerCamera>.Instance.AddActiveUIElement(Blocker);
            _blocks = true;
        }
        Sounds.Play("rustle", null, 0.7f);
        Core.Log.Msg($"gifts: showing the card of {from}");
    }

    private static RectTransform Picture(Transform parent, string name, Color colour, Sprite? sprite = null)
    {
        var rect = new GameObject(name).AddComponent<RectTransform>();
        rect.SetParent(parent, false);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = colour;
        image.sprite = sprite;
        image.raycastTarget = false;
        return rect;
    }

    private readonly record struct Line(string Name, string Text, float Size, Color Ink, FontStyles Style, TextAlignmentOptions Align, float Top, float High);

    private static Line[] Lines(string from)
    {
        var ink = new Color(0.15f, 0.13f, 0.16f);
        return new Line[]
        {
            new("title", L10n.T("Merry Christmas 2026!"), 58f, new Color(0.6f, 0.07f, 0.08f), FontStyles.Bold, TextAlignmentOptions.Center, 100f, 90f),
            new("text", Friends.Card(from), 34f, ink, FontStyles.Normal, TextAlignmentOptions.TopLeft, 220f, 480f),
            new("from", from, 44f, ink, FontStyles.Bold | FontStyles.Italic, TextAlignmentOptions.Right, 715f, 70f),
        };
    }

    private static void Write(TMP_Text text, Line line, float scale)
    {
        text.rectTransform.sizeDelta = new Vector2(Column, line.High);
        text.font = Singleton<HUD>.Instance.selectedItemLabel.font;
        text.color = line.Ink;
        text.fontStyle = line.Style;
        text.alignment = line.Align;
        text.lineSpacing = 8f;
        text.enableWordWrapping = true;
        text.enableAutoSizing = true;
        text.fontSizeMin = 18f * scale;
        text.fontSizeMax = line.Size * scale;
        text.text = line.Text;
    }

    /// <summary>Draws the same card into a texture, for the letter on the wall. Needs the game's HUD for its font.</summary>
    internal static void Draw(string from, RenderTexture onto)
    {
        _paper = _paper != null ? _paper : Paper();
        var cmd = new CommandBuffer { name = "WhiteChristmas letter" };
        var made = new List<GameObject>();
        try
        {
            cmd.Blit(_paper.texture, onto);
            cmd.SetRenderTarget(onto);
            cmd.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(-Wide / 2f, Wide / 2f, -High, 0f, -10f, 10f));
            // The font shader takes the width of its soft edge from the size of the screen.
            cmd.SetGlobalVector("_ScreenParams", new Vector4(onto.width, onto.height, 1f + 1f / onto.width, 1f + 1f / onto.height));
            foreach (var line in Lines(from))
            {
                var go = new GameObject("WhiteChristmas letter " + line.Name);
                made.Add(go);
                var text = go.AddComponent<TextMeshPro>();
                text.rectTransform.pivot = new Vector2(0.5f, 1f);
                text.rectTransform.position = new Vector3(0f, -line.Top, 0f);
                // Text in the world is ten times smaller than on a canvas.
                Write(text, line, 10f);
                text.ForceMeshUpdate(true, true);
                // Other scripts bring their own font on a child.
                foreach (var part in go.GetComponentsInChildren<MeshFilter>())
                    if (part.sharedMesh != null) cmd.DrawMesh(part.sharedMesh, part.transform.localToWorldMatrix, part.GetComponent<MeshRenderer>().sharedMaterial, 0, 0);
            }
            Graphics.ExecuteCommandBuffer(cmd);
        }
        finally
        {
            cmd.Release();
            foreach (var go in made) Object.Destroy(go);
        }
    }

    // Heavy paper with a soft grain, a striped border like a candy cane and a thin gold line.
    private static Sprite Paper()
    {
        const int w = 380, h = 430, border = 17;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Il2CppStructArray<Color32>(w * h);
        Color sheet = new(0.93f, 0.92f, 0.9f), red = new(0.68f, 0.08f, 0.09f), gold = new(0.78f, 0.6f, 0.25f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int rim = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                float grain = 0.95f + 0.05f * Mathf.PerlinNoise(x * 0.31f, y * 0.31f) - 0.03f * Mathf.PerlinNoise(x * 0.02f + 9f, y * 0.02f);
                float stripe = Mathf.Clamp01((Mathf.Abs(Mathf.Repeat((x + y) / 26f, 1f) - 0.5f) - 0.25f) * 13f + 0.5f);
                var c = rim < border ? Color.Lerp(sheet, red, stripe) : rim is >= border + 5 and < border + 7 ? gold : sheet;
                c *= grain;
                c.a = Mathf.Clamp01(rim + 0.5f);
                pixels[y * w + x] = c;
            }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static void Remove()
    {
        if (_blocks && PlayerSingleton<PlayerCamera>.InstanceExists) PlayerSingleton<PlayerCamera>.Instance.RemoveActiveUIElement(Blocker);
        _blocks = false;
        if (_root != null) Object.Destroy(_root);
        _root = null;
        _card = null;
        _group = null;
        _openedAt = _closedAt = -1f;
    }

    internal static void End()
    {
        Waiting.Clear();
        Remove();
    }
}
