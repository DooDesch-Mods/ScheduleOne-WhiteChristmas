using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.Vehicles;

namespace WhiteChristmas.Snow;

/// <summary>Hands the closest street lamps, headlights and torches to the flakes and the haze, which light up in front of
/// them during a storm. They take no light from the game, so without this they are grey under a lamp.</summary>
internal static class StormLamps
{
    /// <summary>WC_LAMPS in Air.hlsl.</summary>
    private const int Most = 12;
    private const float Reach = 50f;
    private const int ReadPerFrame = 40;

    private static readonly int AtId = Shader.PropertyToID("_WC_StormLampAt"), HueId = Shader.PropertyToID("_WC_StormLampHue"),
        WayId = Shader.PropertyToID("_WC_StormLampWay"), AnyId = Shader.PropertyToID("_WC_StormLamps");

    private sealed class Lamp
    {
        internal Light Light = null!;
        internal Vector3 At;
        internal bool Moves;
        /// <summary>Nothing above it; null until it was first close enough to ask. The flakes know no walls, so a lamp in a
        /// room would shine through them.</summary>
        internal bool? Outside;
        internal float Far;
    }

    // A lamp keeps its slot while it is close: the flakes around lamps are shared out by slot.
    private sealed class Slot
    {
        internal Lamp? Lamp;
        internal bool Wanted;
        internal float Power;
    }

    private static readonly Slot[] Slots = Enumerable.Range(0, Most).Select(_ => new Slot()).ToArray();
    private static Dictionary<int, Lamp> _known = new(), _fresh = new();
    private static readonly List<Lamp> Close = new();
    private static Il2CppArrayBase<Light>? _found;
    private static Il2CppStructArray<Vector4>? _at, _hue, _way;
    private static int _next;
    private static float _nextSearch, _nextPick;
    private static bool _lit;

    internal static void Begin()
    {
        _at = new Il2CppStructArray<Vector4>(Most);
        _hue = new Il2CppStructArray<Vector4>(Most);
        _way = new Il2CppStructArray<Vector4>(Most);
        _nextSearch = _nextPick = 0f;
        _lit = false;
        Shader.SetGlobalFloat(AnyId, 0f);
    }

    internal static void Tick(float storm, Vector3 cam)
    {
        if (storm <= 0f)
        {
            if (_lit) Shader.SetGlobalFloat(AnyId, 0f);
            _lit = false;
            return;
        }
        Search();
        if (Time.unscaledTime >= _nextPick)
        {
            _nextPick = Time.unscaledTime + 0.25f;
            Pick(cam);
        }
        Publish();
    }

    // Cars and torches come and go, so the search runs again now and then. The map holds over a thousand lamps: they are
    // read a few per frame.
    private static void Search()
    {
        if (_found == null)
        {
            if (Time.unscaledTime < _nextSearch) return;
            _found = Object.FindObjectsOfType<Light>(true);
            _next = 0;
            _fresh.Clear();
        }
        for (int end = Mathf.Min(_next + ReadPerFrame, _found.Length); _next < end; _next++)
        {
            var light = _found[_next];
            if (light == null || light.type != LightType.Point && light.type != LightType.Spot || light.range < 2f) continue;
            int id = light.GetInstanceID();
            if (!_known.TryGetValue(id, out var lamp))
                lamp = new Lamp
                {
                    Light = light,
                    Moves = light.GetComponentInParent<LandVehicle>() != null || light.GetComponentInParent<Player>() != null
                        || light.GetComponentInParent<PlayerCamera>() != null || light.GetComponentInParent<Il2CppScheduleOne.NPCs.NPC>() != null,
                };
            lamp.At = light.transform.position;
            _fresh[id] = lamp;
        }
        if (_next < _found.Length) return;
        bool first = _known.Count == 0;
        (_known, _fresh) = (_fresh, _known);
        _fresh.Clear();
        _found = null;
        _nextSearch = Time.unscaledTime + 60f;
        if (first) Core.Log.Msg($"snowfall: {_known.Count} lamps can shine into the storm, {_known.Values.Count(l => l.Moves)} of them move");
    }

    private static void Pick(Vector3 cam)
    {
        Close.Clear();
        foreach (var lamp in _known.Values)
        {
            if (lamp.Moves && lamp.Light != null) lamp.At = lamp.Light.transform.position;
            lamp.Far = (lamp.At - cam).sqrMagnitude;
            if (lamp.Far > Reach * Reach || !Burns(lamp)) continue;
            if (!lamp.Moves && !(lamp.Outside ??= Tracks.UnderOpenSky(lamp.At))) continue;
            Close.Add(lamp);
        }
        // What is just switched on in the hand is not known yet.
        foreach (var light in PlayerSingleton<PlayerCamera>.Instance.GetComponentsInChildren<Light>(false))
        {
            if (light == null || light.type != LightType.Spot || !light.enabled || _known.ContainsKey(light.GetInstanceID())) continue;
            var held = new Lamp { Light = light, Moves = true, At = light.transform.position };
            _known[light.GetInstanceID()] = held;
            Close.Add(held);
        }
        Close.Sort((a, b) => a.Far.CompareTo(b.Far));
        if (Close.Count > Most) Close.RemoveRange(Most, Close.Count - Most);

        foreach (var slot in Slots) slot.Wanted = slot.Lamp != null && Close.Remove(slot.Lamp);
        foreach (var lamp in Close)
        {
            var free = Array.Find(Slots, s => s.Lamp == null);
            if (free == null) break; // the next round finds the slot that is fading out now
            free.Lamp = lamp;
            free.Wanted = true;
            free.Power = 0f;
        }
        Close.Clear();
    }

    private static bool Burns(Lamp lamp) => lamp.Light != null && lamp.Light.enabled && lamp.Light.intensity > 0.01f && lamp.Light.gameObject.activeInHierarchy;

    private static void Publish()
    {
        if (_at == null || _hue == null || _way == null) return;
        bool any = false;
        for (int i = 0; i < Most; i++)
        {
            var slot = Slots[i];
            bool burns = slot.Lamp != null && slot.Wanted && Burns(slot.Lamp);
            slot.Power = Mathf.MoveTowards(slot.Power, burns ? 1f : 0f, Time.deltaTime * 2.5f);
            if (slot.Lamp == null || slot.Lamp.Light == null || slot.Power <= 0f && !burns)
            {
                // A lamp that is gone leaves its slot at once, one that only went out keeps it while it is close.
                if (slot.Lamp != null && (slot.Lamp.Light == null || !slot.Wanted)) slot.Lamp = null;
                slot.Power = 0f;
                _at[i] = _hue[i] = _way[i] = Vector4.zero;
                continue;
            }
            any = true;
            var light = slot.Lamp.Light;
            var at = slot.Lamp.Moves ? light.transform.position : slot.Lamp.At;
            var way = light.transform.forward;
            float range = light.range;
            _at[i] = new Vector4(at.x, at.y, at.z, (slot.Lamp.Moves ? -1f : 1f) / (range * range));

            var colour = light.color.linear;
            if (light.useColorTemperature)
            {
                var warmth = Mathf.CorrelatedColorTemperatureToRGB(light.colorTemperature);
                colour = new Color(colour.r * warmth.r, colour.g * warmth.g, colour.b * warmth.b);
            }
            // The lamps of the game differ a lot in intensity; their snow only a little, so that none burns out.
            float bright = 3.2f * light.intensity / (light.intensity + 1f) * (slot.Lamp.Moves ? 0.6f : 1f) * slot.Power / Mathf.Max(0.001f, colour.maxColorComponent);
            bool spot = light.type == LightType.Spot;
            float rim = spot ? Mathf.Cos(light.spotAngle * 0.5f * Mathf.Deg2Rad) : -2f;
            float core = spot ? Mathf.Cos(Mathf.Min(light.innerSpotAngle, light.spotAngle * 0.8f) * 0.5f * Mathf.Deg2Rad) : -1f;
            _hue[i] = new Vector4(colour.r * bright, colour.g * bright, colour.b * bright, rim);
            _way[i] = new Vector4(way.x, way.y, way.z, 1f / Mathf.Max(0.01f, core - rim));
        }
        _lit = any;
        Shader.SetGlobalFloat(AnyId, any ? 1f : 0f);
        if (!any) return;
        Shader.SetGlobalVectorArray(AtId, _at);
        Shader.SetGlobalVectorArray(HueId, _hue);
        Shader.SetGlobalVectorArray(WayId, _way);
    }

    /// <summary>True while a lamp shines into the storm.</summary>
    internal static bool Lit => _lit;

    internal static string Describe() => $"{Slots.Count(s => s.Power > 0f)} of {_known.Count} lamps shine into the storm";

    internal static void End()
    {
        foreach (var slot in Slots) { slot.Lamp = null; slot.Wanted = false; slot.Power = 0f; }
        _known.Clear();
        _fresh.Clear();
        _found = null;
        _at = _hue = _way = null;
        _lit = false;
        Shader.SetGlobalFloat(AnyId, 0f);
    }
}
