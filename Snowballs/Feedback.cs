using DooDesch.Localization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.UI;
using Il2CppTMPro;
using UnityEngine.UI;
using WhiteChristmas.Net;

namespace WhiteChristmas.Snowballs;

/// <summary>What the player sees and feels: hit calls with a streak at the crosshair, and snow in the face when hit.</summary>
internal static class Feedback
{
    private const float StreakSeconds = 6f;

    private sealed class Flake
    {
        internal RectTransform Rect = null!;
        internal Image Image = null!;
        internal float Born, Life, Slide, Alpha, Shade = 1f;
    }

    private static GameObject? _root;
    private static TextMeshProUGUI? _call, _big;
    private static Image? _white;
    private static float _whiteBorn = -100f, _whiteSeconds = 1f, _whiteMost;
    private static float _callBorn = -10f, _bigBorn = -10f, _bigSeconds = 1f, _lastHit = -100f;
    private static int _streak;
    private static readonly List<Flake> Lens = new();
    private static Sprite? _blot, _burst;
    private static Image? _spot;
    private static float _spotBorn, _spotSeconds = 1f;

    internal static void Begin()
    {
        Balls.Struck += OnPlayerStruck;
        var canvas = Singleton<HUD>.Instance.canvas;
        _root = new GameObject("WhiteChristmas Feedback");
        var rect = _root.AddComponent<RectTransform>();
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.SetAsFirstSibling();

        var white = new GameObject("white").AddComponent<RectTransform>();
        white.SetParent(rect, false);
        white.anchorMin = Vector2.zero; white.anchorMax = Vector2.one;
        white.offsetMin = white.offsetMax = Vector2.zero;
        _white = white.gameObject.AddComponent<Image>();
        _white.raycastTarget = false;
        _white.enabled = false;

        _call = Label("call", rect, new Vector2(0, 92), 34);
        _big = Label("big", rect, new Vector2(0, 230), 110);
    }

    private static TextMeshProUGUI Label(string name, RectTransform parent, Vector2 at, float size)
    {
        var r = new GameObject(name).AddComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchoredPosition = at;
        r.sizeDelta = new Vector2(1500, size * 2.6f);
        var label = r.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = Singleton<HUD>.Instance.selectedItemLabel.font;
        label.fontSize = size;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.text = "";
        return label;
    }

    /// <summary>Large letters over the crosshair for that many seconds.</summary>
    internal static void Big(string text, Color colour, float seconds)
    {
        if (_big == null) return;
        _big.text = text;
        _big.color = colour;
        _bigBorn = Time.time;
        _bigSeconds = seconds;
    }

    /// <summary>A flash in the eyes: the view turns white at once and comes back within that many seconds.</summary>
    internal static void Flash(float most, float seconds)
    {
        _whiteBorn = Time.time;
        _whiteMost = Mathf.Clamp01(most) * (Options.Bright ? 1f : 0.2f);
        _whiteSeconds = seconds;
    }

    /// <summary>What stays in the eye after a flash: a spot that moves with the view, changes its colour and fades.</summary>
    internal static void Afterimage(Vector2 at, float seconds)
    {
        if (_root == null) return;
        if (_spot == null)
        {
            var r = new GameObject("afterimage").AddComponent<RectTransform>();
            r.SetParent(_root.transform, false);
            r.SetAsFirstSibling();
            r.sizeDelta = new Vector2(900f, 900f);
            _spot = r.gameObject.AddComponent<Image>();
            _spot.sprite = _burst != null ? _burst : _burst = Burst();
            _spot.raycastTarget = false;
        }
        _spot.rectTransform.anchorMin = _spot.rectTransform.anchorMax = at;
        _spotBorn = Time.time;
        _spotSeconds = seconds;
    }

    private static readonly Color[] Burnt = { new(0.8f, 1f, 0.4f), new(0.25f, 0.95f, 0.75f), new(0.85f, 0.2f, 0.75f), new(0.3f, 0.12f, 0.55f), new(0.08f, 0.06f, 0.25f) };

    private static void FadeSpot()
    {
        if (_spot == null) return;
        float t = (Time.time - _spotBorn) / _spotSeconds;
        bool on = t < 1f;
        if (_spot.enabled != on) _spot.enabled = on;
        if (!on) return;
        float f = t * (Burnt.Length - 1);
        var colour = Color.Lerp(Burnt[(int)f], Burnt[Mathf.Min((int)f + 1, Burnt.Length - 1)], f - (int)f);
        // It comes and goes a little, as with every blink.
        colour.a = (Options.Bright ? 0.7f : 0.25f) * Mathf.Pow(1f - t, 1.2f) * (0.85f + 0.15f * Mathf.Sin(Time.time * 2.3f));
        _spot.color = colour;
        _spot.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.8f, t);
    }

    // A ball with soft rays, the shape of the shell that burnt itself in.
    private static Sprite Burst()
    {
        const int n = 192;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Il2CppStructArray<Color32>(n * n);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                float d = MathF.Sqrt(u * u + v * v), way = MathF.Atan2(v, u);
                // Fine rays of uneven length around a burnt middle, all of it out of focus.
                float rays = 0.5f + 0.3f * MathF.Sin(way * 23f + 2f * MathF.Sin(way * 3f)) + 0.2f * MathF.Sin(way * 37f + 1f);
                float a = 0.8f * MathF.Exp(-d * d * 11f) + 0.55f * rays * MathF.Exp(-d * d * 4.5f) * Math.Clamp(d * 5f, 0f, 1f);
                pixels[y * n + x] = new Color(1f, 1f, 1f, Math.Clamp(a, 0f, 1f) * Math.Clamp((1f - d) * 3f, 0f, 1f));
            }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static void Fade()
    {
        if (_white == null) return;
        float left = 1f - (Time.time - _whiteBorn) / _whiteSeconds, a = left <= 0f ? 0f : _whiteMost * Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, left * 1.5f));
        if (_white.enabled != a > 0f) _white.enabled = a > 0f;
        if (a > 0f) _white.color = new Color(1f, 0.99f, 0.95f, a);
    }

    /// <summary>A ball of the local player hit a person; true for the face.</summary>
    internal static event Action<bool>? Landed;

    /// <summary>The local player hit somebody.</summary>
    internal static void Hit(bool head)
    {
        _streak = Time.time - _lastHit < StreakSeconds ? _streak + 1 : 1;
        _lastHit = Time.time;
        string text = head ? L10n.T("Right in the face!") : L10n.T("Hit!");
        if (_streak > 1) text += "  x" + _streak;
        Say(text, head ? new Color(1f, 0.82f, 0.35f) : new Color(0.86f, 0.94f, 1f));
        if (head || _streak > 2) Sounds.Play("ding", null, 0.4f, 0.9f + 0.09f * Mathf.Min(_streak, 8));
        PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(head ? 0.22f : 0.12f, 0.12f);
        Landed?.Invoke(head);
    }

    internal static void Say(string text) => Say(text, new Color(0.86f, 0.94f, 1f));

    internal static void Say(string text, Color colour)
    {
        if (_call == null) return;
        _call.text = text;
        _call.color = colour;
        _callBorn = Time.time;
    }

    private static void OnPlayerStruck(Balls.PlayerHit hit)
    {
        if (hit.Peer >= 0 && hit.Npc < 0 && hit.Peer == Bus.LocalPeer) Hit(hit.Head);
        if (hit.Victim != Bus.LocalPeer) return;
        var cam = PlayerSingleton<PlayerCamera>.Instance;
        cam.StartCameraShake(hit.Head ? 0.8f : 0.45f, 0.3f);
        cam.JoltCamera();
        Sounds.PlayAny("splat", 3, null, 0.8f);
        // Only snow from the front lands on the eyes.
        bool front = Vector3.Dot(new Vector3(hit.Dx, hit.Dy, hit.Dz), cam.transform.forward) < 0.2f;
        if (front) Blind(hit.Head ? 9 : 4, hit.Coal);
    }

    /// <summary>Coal dust in the face.</summary>
    internal static void Soot(int blots, float shake)
    {
        PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(shake, 0.25f);
        Blind(blots, true);
    }

    private static void Blind(int blots, bool coal = false)
    {
        if (_root == null) return;
        for (int i = 0; i < blots; i++)
        {
            var go = new GameObject("snow on the eyes");
            var r = go.AddComponent<RectTransform>();
            r.SetParent(_root.transform, false);
            r.anchorMin = r.anchorMax = new Vector2(Random.Range(0.08f, 0.92f), Random.Range(0.12f, 0.95f));
            float s = Random.Range(160f, 520f);
            r.sizeDelta = new Vector2(s, s * Random.Range(0.75f, 1.15f));
            r.localRotation = Quaternion.Euler(0, 0, Random.Range(0f, 360f));
            var image = go.AddComponent<Image>();
            image.sprite = _blot != null ? _blot : _blot = Blot();
            image.raycastTarget = false;
            Lens.Add(new Flake { Rect = r, Image = image, Born = Time.time, Life = Random.Range(1.8f, 3.6f), Slide = Random.Range(12f, 60f), Shade = coal ? 0.05f : 1f, Alpha = Random.Range(0.75f, 0.97f) });
        }
    }

    // A clump of snow pressed against the eye: solid in the middle, crumbs around it.
    private static Sprite Blot()
    {
        const int n = 160;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Il2CppStructArray<Color32>(n * n);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                float d = Mathf.Sqrt(u * u + v * v);
                float edge = Mathf.PerlinNoise(u * 2.6f + 7, v * 2.6f + 3) * 0.5f + Mathf.PerlinNoise(u * 9f + 17, v * 9f + 31) * 0.28f;
                float a = Mathf.SmoothStep(0, 1, Mathf.Clamp01((0.42f + edge - d) / 0.22f)) * Mathf.Clamp01((1f - d) * 6f);
                float shade = 0.86f + 0.14f * Mathf.PerlinNoise(u * 6f + 50, v * 6f + 60);
                pixels[y * n + x] = new Color(shade * 0.95f, shade * 0.98f, 1f, a);
            }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    internal static void Tick()
    {
        Fade();
        FadeSpot();
        Pop(_call, _callBorn, 0.9f);
        Pop(_big, _bigBorn, _bigSeconds);
        for (int i = Lens.Count - 1; i >= 0; i--)
        {
            var f = Lens[i];
            float t = (Time.time - f.Born) / f.Life;
            if (f.Rect == null || t >= 1f)
            {
                if (f.Rect != null) Object.Destroy(f.Rect.gameObject);
                Lens.RemoveAt(i);
                continue;
            }
            f.Rect.anchoredPosition += Vector2.down * f.Slide * t * Time.deltaTime;
            f.Image.color = new Color(f.Shade, f.Shade, f.Shade, f.Alpha * (1f - t * t));
        }
    }

    private static void Pop(TextMeshProUGUI? label, float born, float seconds)
    {
        if (label == null) return;
        float t = Time.time - born;
        float pop = t < 0.12f ? Mathf.Lerp(0.6f, 1.25f, t / 0.12f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((t - 0.12f) / 0.12f));
        label.transform.localScale = Vector3.one * pop;
        label.alpha = 1f - Mathf.Clamp01((t - seconds) / 0.35f);
    }

    internal static void End()
    {
        Balls.Struck -= OnPlayerStruck;
        Lens.Clear();
        if (_root != null) Object.Destroy(_root);
        _root = null;
        _call = _big = null;
        _white = _spot = null;
        _whiteBorn = -100f;
    }
}
