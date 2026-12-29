using DooDesch.Localization;
using HarmonyLib;
using Il2CppScheduleOne;
using Il2CppScheduleOne.Combat;
using Il2CppScheduleOne.UI;
using MelonLoader;
using WhiteChristmas.Snow;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// The local player's hands: the snowball key scoops snow into the inventory, as long as it is held. The chosen ball
/// lies in the hand; hold the left mouse button to wind up and let go to throw, the right button sniffs it.
/// </summary>
internal static class Hands
{
    private enum State { Empty, Scooping, Holding, Winding, Throwing, Sniffing }

    private const float ScoopSeconds = 0.42f, AgainSeconds = 0.12f, WindSeconds = 0.75f, ThrowSeconds = 0.34f;
    // The ball comes up to the face, then goes up the nose in a few pulls.
    private const float FaceSeconds = 0.4f, InhaleSeconds = 0.85f;
    private const int Pulls = 3;
    private const float SlowThrow = 10f, FastThrow = 25f, BiggestBall = 1.8f;

    private static MelonPreferences_Entry<KeyCode> _key = null!;
    private static State _state;
    private static float _since, _wind, _size = 1f, _nextLook;
    private static Transform? _ball;
    private static PunchController? _punch;
    // Which snow is in the hand, and which one the scoop under way brings up.
    private static bool _yellow, _scoopYellow, _putAway, _onSnow;
    private static Vector3 _sniffFrom, _sniffScale, _leaning;
    private static int _pull;

    private sealed class Grain
    {
        internal Transform Body = null!;
        internal Vector3 From, To;
        internal float Born, Life, Size;
    }

    private static readonly List<Grain> Grains = new();
    private static readonly Vector3 Face = new(0f, -0.011f, 0.047f);
    private const string SniffLabel = "whitechristmas sniff";
    // The game shows the arms as a miniature close to the camera. _rest brings the hand with the ball into the view.
    private static Vector3 _rest = new(0.03f, -0.004f, 0.03f);
    private static float _restLoad = 0.35f;

    /// <summary>While the hands are full of snow, the game's fists rest.</summary>
    internal static bool Busy => _state != State.Empty;

    internal static void Init()
    {
        var cat = MelonPreferences.CreateCategory("WhiteChristmas", "White Christmas");
        _key = cat.CreateEntry("SnowballKey", KeyCode.G, "Snowball key", "Hold it to pick up snow.");
    }

    internal static void Begin() { _state = State.Empty; _putAway = false; _nextLook = 0f; }

    internal static void Tick()
    {
        bool can = CanUseHands() && !Rolling.Push.Engaged;
        if (!can) { LetGo(); Controls.Set(Controls.Show.Nothing, _key.Value); return; }
        _since += Time.deltaTime;
        var held = _putAway ? null : SnowItems.Held(out _yellow);
        bool other = held == null && !_putAway && !SnowItems.HoldsNothing;
        if (other && _state is not (State.Empty or State.Scooping)) LetGo();

        switch (_state)
        {
            case State.Empty:
                if (held != null) Hold();
                else if (Input.GetKey(_key.Value) && !GameInput.IsTyping) TryScoop();
                break;
            case State.Scooping:
                Lean(new Vector3(0.006f, -0.075f, 0.02f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(_since / ScoopSeconds)));
                if (_since > ScoopSeconds * 0.55f && _ball == null) Form(_scoopYellow);
                if (_since >= ScoopSeconds) TakeScoop();
                break;
            case State.Holding:
                if (held == null) { LetGo(); break; }
                if (_ball == null || (_ball.GetComponent<MeshRenderer>().sharedMaterial == YellowSnow.Material) != _yellow) Form(_yellow);
                if (GameInput.GetButtonDown(GameInput.ButtonCode.SecondaryClick)) StartSniff();
                else if (GameInput.GetButton(GameInput.ButtonCode.PrimaryClick)) { _state = State.Winding; _wind = 0; }
                else if (Input.GetKey(_key.Value) && !GameInput.IsTyping && _since > AgainSeconds
                    && (held.Quantity < SnowItems.Stack || Input.GetKeyDown(_key.Value))) TryScoop();
                break;
            case State.Winding:
                if (held == null) { LetGo(); break; }
                _wind = Mathf.Min(1f, _wind + Time.deltaTime / WindSeconds);
                SetLoad(_wind);
                Lean(Random.insideUnitSphere * 0.0012f * _wind * _wind);
                if (GameInput.GetButtonDown(GameInput.ButtonCode.SecondaryClick)) { Hold(); break; }
                if (!GameInput.GetButton(GameInput.ButtonCode.PrimaryClick)) Throw(held);
                break;
            case State.Sniffing:
                if (held == null) { LetGo(); break; }
                ToTheNose(held);
                break;
            case State.Throwing:
                if (_since < ThrowSeconds) { Lean(_leaning * (1f - Mathf.SmoothStep(0, 1, _since / ThrowSeconds))); break; }
                _leaning = Vector3.zero;
                if (held != null) Hold(); else LetGo();
                break;
        }
        Inhale();
        Grip.Wanted = _state is State.Holding or State.Winding or State.Sniffing || _state == State.Scooping && _ball != null ? 1f : 0f;
        ShowKeys(other);
    }

    private static void ShowKeys(bool other)
    {
        if (Time.time >= _nextLook)
        {
            _nextLook = Time.time + 0.3f;
            _onSnow = SnowField.Amount >= 0.3f && Tracks.UnderOpenSky(Player.Local.PlayerBasePosition);
        }
        var show = _state is State.Holding or State.Winding or State.Throwing or State.Sniffing ? Controls.Show.Ball
            : _state == State.Empty && !other && _onSnow ? Controls.Show.PickUp : Controls.Show.Nothing;
        if (_state == State.Empty && Fireworks.Lighting.Held != null) show = Fireworks.Lighting.Held == Fireworks.Wares.Bell ? Controls.Show.Bell : Controls.Show.Firework;
        // The list stays as it is while the arm goes down for more.
        if (_state != State.Scooping) Controls.Set(show, _key.Value);
    }

    internal static bool CanUseHands()
    {
        var p = Player.Local;
        return p != null && p.Health.IsAlive && p.CurrentVehicle == null && !p.IsRagdolled
            && PlayerSingleton<PlayerCamera>.InstanceExists && PlayerSingleton<PlayerCamera>.Instance.ActiveUIElementCount == 0
            && Singleton<PauseMenu>.InstanceExists && !Singleton<PauseMenu>.Instance.IsPaused
            && Singleton<ViewmodelAvatar>.InstanceExists && PlayerSingleton<PlayerInventory>.InstanceExists
            && !InOpening();
    }

    // In the opening of a new game the player only watches. The game never takes IsPlaying back afterwards,
    // it switches the whole intro off, so both have to be asked.
    private static bool InOpening()
    {
        if (!Singleton<Il2CppScheduleOne.Cutscenes.IntroManager>.InstanceExists) return false;
        var intro = Singleton<Il2CppScheduleOne.Cutscenes.IntroManager>.Instance;
        return intro.IsPlaying && intro.gameObject.activeInHierarchy;
    }

    private static void TryScoop()
    {
        if (SnowField.Amount < 0.3f) return;
        Vector3 feet = Player.Local.PlayerBasePosition;
        if (!Tracks.UnderOpenSky(feet))
        {
            if (Input.GetKeyDown(_key.Value)) Feedback.Say(L10n.T("No snow here"));
            return;
        }
        Vector3 look = PlayerSingleton<PlayerCamera>.Instance.transform.forward;
        Vector3 spot = feet + new Vector3(look.x, 0, look.z).normalized * 0.65f;
        _scoopYellow = YellowSnow.Near(spot) || YellowSnow.Near(feet);
        // Holding the key asks every frame; the log needs it once per press.
        if (Input.GetKeyDown(_key.Value) && !SnowItems.Known(_scoopYellow)) return;
        if (!SnowItems.Fits(_scoopYellow))
        {
            if (Input.GetKeyDown(_key.Value)) Feedback.Say(L10n.T("Your inventory is full."));
            return;
        }
        bool holding = _state == State.Holding;
        _state = State.Scooping;
        _since = 0;
        if (!holding)
        {
            // The hand has to be free; what was in it stays away, the ball takes its place.
            PlayerSingleton<PlayerInventory>.Instance.SetEquippingEnabled(false);
            _putAway = true;
            ShowArms();
        }
        else if (_ball != null) { Object.Destroy(_ball.gameObject); _ball = null; }
        Tracks.Dent(spot, 0.24f, 0.9f, 0.7f);
        Effects.Burst("Scoop", spot + Vector3.up * 0.12f, Vector3.up);
        Sounds.Play("scoop", null, 0.7f, Random.Range(0.95f, 1.1f));
        if (_scoopYellow) YellowSnow.TellScooped();
    }

    private static void TakeScoop()
    {
        FreeBar(false);
        if (!SnowItems.Add(_scoopYellow)) { Core.Log.Msg("snowballs: the ball did not fit into the inventory"); LetGo(); return; }
        _yellow = _scoopYellow;
        Hold();
    }

    // The ball in the chosen slot goes into the hand.
    private static void Hold()
    {
        if (_state == State.Empty || _state == State.Throwing) ShowArms();
        _state = State.Holding;
        _since = 0;
        Lean(Vector3.zero);
        SetLoad(0);
        if (_ball == null) Form(_yellow);
    }

    private static void StartSniff()
    {
        _state = State.Sniffing;
        _since = 0;
        _pull = 0;
        if (_ball == null) return;
        _sniffFrom = PlayerSingleton<PlayerCamera>.Instance.transform.InverseTransformPoint(_ball.position);
        _sniffScale = _ball.localScale;
    }

    // The hand brings the ball right in front of the eyes; then it goes up the nose in pulls, grain by grain.
    private static void ToTheNose(Il2CppScheduleOne.ItemFramework.ItemSlot held)
    {
        var cam = PlayerSingleton<PlayerCamera>.Instance;
        float inhale = Mathf.Clamp01((_since - FaceSeconds) / InhaleSeconds) * Pulls;
        int pull = Mathf.Min(Pulls, Mathf.CeilToInt(inhale));
        float inPull = inhale - Mathf.Floor(inhale), strength = inhale > 0f && inhale < Pulls ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(inPull * 1.5f)) : 0f;
        _leaning = (Face - _sniffFrom) * Mathf.SmoothStep(0, 1, _since / FaceSeconds);
        Lean(_leaning + Random.insideUnitSphere * 0.0005f * strength);
        cam.FoVChangeSmoother.AddOverride(-6f * Mathf.SmoothStep(0, 1, _since / FaceSeconds) - 4f * strength, 8, SniffLabel);
        if (pull > _pull)
        {
            if (_pull == 0) Sniff.Snort();
            _pull = pull;
            cam.StartCameraShake(0.18f, 0.15f);
            DrawIn(26);
        }
        if (_ball != null && inhale > 0f)
        {
            float gone = (Mathf.Floor(inhale) + Mathf.SmoothStep(0, 1, inPull * 1.5f)) / Pulls;
            _ball.localScale = _sniffScale * Mathf.Max(0.02f, 1f - gone);
            _ball.Rotate(0f, 0f, 260f * strength * Time.deltaTime, Space.Self);
        }
        if (_since < FaceSeconds + InhaleSeconds) return;
        bool yellow = _yellow;
        Drop();
        cam.FoVChangeSmoother.RemoveOverride(SniffLabel);
        held.ChangeQuantity(-1, false);
        _state = State.Throwing;
        _since = 0;
        Sniff.Take(yellow);
    }

    // Grains leave the ball and rush past the lower edge of the view, where the nose is.
    private static void DrawIn(int count)
    {
        if (_ball == null) return;
        Transform view = PlayerSingleton<PlayerCamera>.Instance.transform;
        Vector3 middle = view.InverseTransformPoint(_ball.position);
        float wide = _ball.lossyScale.x;
        for (int i = 0; i < count; i++)
        {
            var body = Effects.Lump("snow grain", LayerMask.NameToLayer("Viewmodel")).transform;
            var look = body.GetComponent<MeshRenderer>();
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_yellow) look.sharedMaterial = YellowSnow.Material;
            body.SetParent(view, false);
            Vector3 way = Random.onUnitSphere;
            way.z = -Mathf.Abs(way.z);
            var g = new Grain
            {
                Body = body, From = middle + way * wide, To = new Vector3(Random.value < 0.5f ? -0.0035f : 0.0035f, -0.009f, 0.011f),
                Born = Time.time + Random.Range(0f, 0.12f), Life = Random.Range(0.1f, 0.22f), Size = wide * Random.Range(0.035f, 0.12f),
            };
            body.localPosition = g.From;
            body.localScale = Vector3.one * g.Size;
            Grains.Add(g);
        }
    }

    private static void Inhale()
    {
        for (int i = Grains.Count - 1; i >= 0; i--)
        {
            var g = Grains[i];
            float t = (Time.time - g.Born) / g.Life;
            if (g.Body == null || t >= 1f)
            {
                if (g.Body != null) Object.Destroy(g.Body.gameObject);
                Grains.RemoveAt(i);
                continue;
            }
            if (t < 0f) continue;
            g.Body.localPosition = Vector3.Lerp(g.From, g.To, t * t);
            g.Body.localScale = Vector3.one * g.Size * (1f - 0.6f * t);
        }
    }

    // Leaves nothing of a sniff behind that was broken off.
    private static void StopSniff()
    {
        foreach (var g in Grains) if (g.Body != null) Object.Destroy(g.Body.gameObject);
        Grains.Clear();
        _leaning = Vector3.zero;
        if (PlayerSingleton<PlayerCamera>.InstanceExists) PlayerSingleton<PlayerCamera>.Instance.FoVChangeSmoother.RemoveOverride(SniffLabel);
    }

    /// <summary>Both hands go to a ball on the ground and what they held is put away, or they come back.</summary>
    internal static void Yield(bool away)
    {
        if (away)
        {
            LetGo();
            PlayerSingleton<PlayerInventory>.Instance.SetEquippingEnabled(false);
            _putAway = true;
            // The arms hang in the container of the items, which the bar has just switched off.
            PlayerSingleton<PlayerInventory>.Instance.equipContainer.gameObject.SetActive(true);
            ShowArms();
            return;
        }
        FreeBar(true);
        if (!Singleton<ViewmodelAvatar>.InstanceExists || (PlayerSingleton<PlayerInventory>.InstanceExists && SnowItems.OthersUseArms)) return;
        Singleton<ViewmodelAvatar>.Instance.SetVisibility(false);
    }

    internal static void ShowArms()
    {
        if (_punch == null) _punch = Object.FindObjectOfType<PunchController>();
        if (_punch == null) Core.Log.Warning("snowballs: the game's fists were not found; the arms stay hidden");
        else if (_punch.PunchingEnabled) _punch.SetPunchingEnabled(false);
        var arms = Singleton<ViewmodelAvatar>.Instance;
        arms.SetVisibility(true);
        if (_punch != null)
        {
            arms.SetAnimatorController(_punch.PunchAnimator);
            arms.SetOffset(_punch.ViewmodelAvatarOffset);
        }
        SetLoad(0);
    }

    private static void Lean(Vector3 by) =>
        Singleton<ViewmodelAvatar>.Instance.SetOffset((_punch != null ? _punch.ViewmodelAvatarOffset : Vector3.zero) + _rest + by);

    // A held ball rests with the arm half raised; winding up goes on from there.
    private static void SetLoad(float wind)
    {
        Singleton<ViewmodelAvatar>.Instance.Animator.SetFloat("Load", Mathf.Lerp(_restLoad, 1f, wind));
        PlayerSingleton<PlayerCamera>.Instance.Animator.SetFloat("Load", wind);
    }

    private static void Form(bool yellow)
    {
        Drop();
        _ball = Effects.Lump("held snowball", LayerMask.NameToLayer("Viewmodel")).transform;
        var r = _ball.GetComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (yellow) r.sharedMaterial = YellowSnow.Material;
        Grip.Lay(_ball);
        Sounds.Play("pack", null, 0.5f, Random.Range(1f, 1.15f));
    }

    private static void Drop()
    {
        if (_ball != null) Object.Destroy(_ball.gameObject);
        _ball = null;
    }

    private static void Throw(Il2CppScheduleOne.ItemFramework.ItemSlot? held)
    {
        var cam = PlayerSingleton<PlayerCamera>.Instance;
        Transform view = cam.transform;
        // A quick click still throws a short way.
        float power = Mathf.Max(0.12f, _wind);
        float speed = Mathf.Lerp(SlowThrow, FastThrow, Mathf.Sqrt(power)) / Mathf.Lerp(1f, 1.25f, (_size - 1f) / (BiggestBall - 1f));
        Vector3 from = view.position + view.forward * 0.45f + view.right * 0.16f - view.up * 0.06f;
        // Aim so that the ball crosses the centre of the view, not beside it.
        Vector3 aim = view.position + view.forward * 16f + Vector3.up * 0.35f;
        Vector3 velocity = (aim - from).normalized * speed + Player.Local.VelocityCalculator.Velocity * 0.5f;
        Balls.ThrowMine(from, velocity, _size, _yellow);
        string swing = power >= 0.95f ? "Release_Heavy" : "Release_Light";
        Singleton<ViewmodelAvatar>.Instance.Animator.SetTrigger(swing);
        cam.Animator.SetTrigger(swing);
        cam.Animator.SetFloat("Load", 0f);
        Player.Local.SendPunch();
        Drop();
        _state = State.Throwing;
        _since = 0;
        _size = 1f;
        held?.ChangeQuantity(-1, false);
    }

    // The bar works again. With back, the item from before returns to the hand.
    private static void FreeBar(bool back)
    {
        if (!_putAway) return;
        _putAway = false;
        if (!PlayerSingleton<PlayerInventory>.InstanceExists) return;
        var bag = PlayerSingleton<PlayerInventory>.Instance;
        if (!back) bag.PriorEquippedSlotIndex = -1;
        if (bag.HotbarEnabled) bag.SetEquippingEnabled(true);
    }

    private static void LetGo()
    {
        if (_state == State.Empty) return;
        _state = State.Empty;
        Grip.Wanted = 0f;
        StopSniff();
        Drop();
        FreeBar(true);
        if (PlayerSingleton<PlayerCamera>.InstanceExists) PlayerSingleton<PlayerCamera>.Instance.Animator.SetFloat("Load", 0f);
        if (!Singleton<ViewmodelAvatar>.InstanceExists) return;
        // The next item may have taken the arms over already.
        if (PlayerSingleton<PlayerInventory>.InstanceExists && SnowItems.OthersUseArms) return;
        Singleton<ViewmodelAvatar>.Instance.Animator.SetFloat("Load", 0f);
        Singleton<ViewmodelAvatar>.Instance.SetVisibility(false);
    }

    internal static void End()
    {
        LetGo();
        Controls.End();
    }

    /// <summary>Console: throws a ball without any input and without taking one from the bar.</summary>
    internal static void ThrowNow(float power, float size)
    {
        _yellow = false;
        ShowArms();
        _wind = power;
        _size = Mathf.Clamp(size, 1f, BiggestBall);
        Throw(null);
    }

#if DEBUG
    /// <summary>Console: load, x y z, then the numbers of Grip.Tune; moves the resting arm and tells where the ball is, seen from the camera.</summary>
    internal static string Arms(string[] a)
    {
        if (a.Length > 0) _restLoad = Debugging.DevConsole.Number(a, 0, 0.35f);
        if (a.Length > 3) _rest = new Vector3(Debugging.DevConsole.Number(a, 1, 0f), Debugging.DevConsole.Number(a, 2, 0f), Debugging.DevConsole.Number(a, 3, 0f));
        Grip.Tune(a, 4);
        SetLoad(0f);
        Lean(Vector3.zero);
        if (_ball != null) Form(_yellow);
        var arms = Singleton<ViewmodelAvatar>.Instance;
        var view = PlayerSingleton<PlayerCamera>.Instance.transform;
        string bone(string n, Transform t) => FormattableString.Invariant($"{n} {view.InverseTransformPoint(t.position):0.00}");
        return $"arms active {arms.gameObject.activeInHierarchy}, local {arms.transform.localPosition} turned {arms.transform.localEulerAngles}, "
            + $"{bone("container", arms.RightHandContainer)} scale {arms.RightHandContainer.lossyScale.x:0.00}, {bone("hand parent", arms.RightHandContainer.parent)}, {bone("shoulder", arms.Avatar.RightShoulder)}, "
            + $"controller {(arms.Animator.runtimeAnimatorController == null ? "none" : arms.Animator.runtimeAnimatorController.name)}{(_ball == null ? "" : ", " + bone("ball", _ball))}, load {arms.Animator.GetFloat("Load"):0.00}";
    }

    /// <summary>Console: scoops, throws or sniffs like the keys do.</summary>
    internal static string Do(string what)
    {
        var held = SnowItems.Held(out _yellow);
        switch (what)
        {
            case "scoop": TryScoop(); break;
            case "throw" when _state == State.Holding && held != null: _wind = 0.8f; Throw(held); break;
            case "sniff" when _state == State.Holding: StartSniff(); break;
        }
        return $"hands: {_state}, can use them {CanUseHands()}, held {(held == null ? "nothing" : held.ItemInstance.ID + " x" + held.Quantity)}";
    }
#endif

    [HarmonyPatch(typeof(PunchController), nameof(PunchController.Update))]
    private static class FistsRest
    {
        private static bool Prefix() => !Busy && !Rolling.Push.Engaged;
    }
}
