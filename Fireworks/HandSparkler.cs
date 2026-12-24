using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Figure = WhiteChristmas.Fireworks.Sparks.Figure;

namespace WhiteChristmas.Fireworks;

/// <summary>
/// Sparklers that burn in a hand. The local player sees the stick in front of the camera; from outside, and for everybody
/// else, it is in the hand of the figure. The glow eats its way down and leaves a bare wire.
/// </summary>
internal static class HandSparkler
{
    // Heights on the stick in metres: where the coat starts and ends, and how thin the burnt wire is.
    private const float Top = 0.288f, Bottom = 0.13f, Wire = 0.0013f;
    private const string Pose = "RightArm_Hold_ClosedHand";

    private sealed class Burn
    {
        internal bool Mine;
        internal Player? By;
        internal float Born, Seconds, NextLight, NextCut;
        internal Sparks.Flame Flame = null!, Bead = null!;
        internal AudioSource? Sound;
        internal GameObject? Stick;
        internal readonly Dictionary<int, (Mesh Mesh, Vector3[] Full)> Cut = new();
    }

    private static readonly List<Burn> Burns = new();
#if DEBUG
    /// <summary>Shows the own figure as others see it.</summary>
    internal static bool Outside;
#endif

    internal static void Light(bool mine, Player? by, float seconds)
    {
        var away = Vector3.down * 500f;
        var b = new Burn
        {
            Mine = mine, By = by, Born = Time.time, Seconds = seconds,
            Flame = Sparks.Burning(Figure.Sparkler, away, seconds, new Color(1f, 0.86f, 0.55f), Palette.Gold),
            Bead = Sparks.Glow(away, 0.028f, new Color(1f, 0.42f, 0.1f), seconds),
        };
        var clip = Sounds.Clip("sparkler");
        if (clip != null)
        {
            b.Sound = Sounds.Source("WhiteChristmas sparkler");
            Sounds.Reach(b.Sound, 16f, 2f);
            b.Sound.clip = clip;
            b.Sound.loop = true;
            b.Sound.spatialBlend = mine ? 0f : 1f;
            b.Sound.volume = 0f;
            b.Sound.time = Random.Range(0f, clip.length * 0.9f);
            b.Sound.Play();
        }
        if (by != null)
        {
            Arm(by, true);
            for (float t = 3f; t < seconds; t += 8f) Sparks.Later(t, () => { if (by != null) Onlookers.Awe(by.PlayerBasePosition, 1, 12f); });
        }
        Sounds.Play("lighter", mine ? null : by?.PlayerBasePosition, 0.5f, 1.15f, 14f, 2f);
        Burns.Add(b);
    }

    private static void Arm(Player by, bool up)
    {
        if (by != null && by.Avatar != null && by.Avatar.Animation != null) by.Avatar.Animation.SetBool(Pose, up);
    }

    internal static void LateTick()
    {
        for (int i = Burns.Count - 1; i >= 0; i--)
        {
            var b = Burns[i];
            bool goesOn;
            try { goesOn = Move(b); }
            catch (Exception e) { Core.Log.Error("fireworks: a sparkler goes out early: " + e); goesOn = false; }
            if (goesOn) continue;
            Burns.RemoveAt(i);
            PutOut(b);
        }
    }

    private static bool Move(Burn b)
    {
        float t = Time.time - b.Born;
        if (t >= b.Seconds || (!b.Mine && b.By == null)) return false;
        float height = Mathf.Lerp(Top, Bottom, t / b.Seconds);
        bool outside = !b.Mine || PlayerSingleton<PlayerCamera>.Instance.ViewingAvatar;
#if DEBUG
        outside |= Outside;
#endif
        Transform? stick = outside ? InHand(b) : Lighting.HeldSparkler;
        if (b.Stick != null && b.Stick.activeSelf != outside) b.Stick.SetActive(outside);
        bool seen = stick != null;
        Vector3 at = seen ? stick!.TransformPoint(new Vector3(0f, height, 0f)) : Vector3.down * 500f;
        int layer = LayerMask.NameToLayer(outside ? "Default" : "Viewmodel");
        foreach (var f in new[] { b.Flame, b.Bead }) { f.Show(layer); f.Move(at, Quaternion.identity); }
        b.Bead.Brighten(9f * Random.Range(0.8f, 1.15f));
        if (b.Sound != null)
        {
            b.Sound.transform.position = at;
            b.Sound.pitch = 1f + 0.05f * Mathf.Sin(t * 0.9f) + 0.03f * Mathf.Sin(t * 2.3f + 1f);
            // It flares up at the start and dies down at the end.
            b.Sound.volume = seen ? 0.32f * Sounds.GameVolume() * Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((b.Seconds - t) / 1.2f) : 0f;
        }
        if (!seen) return true;
        if (t >= b.NextLight) { b.NextLight = t + 0.07f; Sparks.Shine(at, Palette.Gold, Random.Range(0.35f, 0.7f), 0.12f, 9f); }
        if (t >= b.NextCut) { b.NextCut = t + 0.1f; foreach (var part in stick!.GetComponentsInChildren<MeshFilter>()) Shorten(b, part, height); }
        return true;
    }

    // The stick in the hand of the figure, made when it is first seen from outside.
    private static Transform? InHand(Burn b)
    {
        if (b.By == null || b.By.Avatar == null) return null;
        var hand = b.By.Avatar.RightHandContainer;
        if (hand == null) return null;
        if (b.Stick == null) b.Stick = Wares.Model(Wares.Sparkler, true, LayerMask.NameToLayer("Default"));
        Vector3 ahead = b.By.transform.forward, up = (Vector3.up + ahead * 0.55f).normalized;
        b.Stick.transform.SetPositionAndRotation(hand.position - up * 0.05f, Quaternion.LookRotation(Vector3.Cross(Vector3.Cross(up, ahead), up), up));
        return b.Stick.transform;
    }

    // What lies above the glow has burnt away: the coat is gone down to the wire, the coloured tip altogether.
    private static void Shorten(Burn b, MeshFilter part, float height)
    {
        int id = part.GetInstanceID();
        if (!b.Cut.TryGetValue(id, out var cut))
        {
            var mesh = Object.Instantiate(part.sharedMesh);
            mesh.name = "WhiteChristmas burnt sparkler";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            part.sharedMesh = mesh;
            cut = (mesh, mesh.vertices.ToArray());
            b.Cut[id] = cut;
        }
        var places = new Il2CppStructArray<Vector3>(cut.Full.Length);
        for (int i = 0; i < cut.Full.Length; i++)
        {
            Vector3 v = cut.Full[i];
            if (v.y > height)
            {
                float wide = MathF.Sqrt(v.x * v.x + v.z * v.z), k = wide > Wire ? Wire / wide : 1f;
                v = new Vector3(v.x * k, Math.Min(v.y, Top), v.z * k);
            }
            places[i] = v;
        }
        cut.Mesh.vertices = places;
    }

    private static void PutOut(Burn b)
    {
        b.Flame.Stop();
        b.Bead.Stop();
        if (b.Sound != null) Object.Destroy(b.Sound.gameObject);
        if (b.Stick != null) Object.Destroy(b.Stick);
        if (b.By != null) Arm(b.By, false);
        if (b.Mine) Lighting.DropHeld();
        foreach (var (mesh, _) in b.Cut.Values) if (mesh != null) Object.Destroy(mesh);
    }

    internal static void End()
    {
        foreach (var b in Burns) PutOut(b);
        Burns.Clear();
    }
}
