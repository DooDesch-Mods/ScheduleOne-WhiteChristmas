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

    private const float ScoopSeconds = 0.42f, AgainSeconds = 0.12f, WindSeconds = 0.75f, ThrowSeconds = 0.34f, SniffSeconds = 0.55f;
    private const float SlowThrow = 10f, FastThrow = 25f, BiggestBall = 1.8f;

    private static MelonPreferences_Entry<KeyCode> _key = null!;
    private static State _state;
    private static float _since, _wind, _size = 1f, _nextLook;
    private static Transform? _ball;
    private static PunchController? _punch;
    // Which snow is in the hand, and which one the scoop under way brings up.
    private static bool _yellow, _scoopYellow, _putAway, _onSnow;
    private static Vector3 _sniffFrom, _sniffScale;
    // The game shows the arms as a miniature close to the camera. _rest brings the hand with the ball into the view.
    private static Vector3 _rest = new(-0.018f, 0.004f, 0.04f);
    private static float _restLoad = 0.35f, _miniature = 0.011f, _above = 0.75f, _along = 0.8f;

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
        bool can = CanUseHands();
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
                if (_since < ThrowSeconds) break;
                if (held != null) Hold(); else LetGo();
                break;
        }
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
        // The list stays as it is while the arm goes down for more.
        if (_state != State.Scooping) Controls.Set(show, _key.Value);
    }

    private static bool CanUseHands()
    {
        var p = Player.Local;
        return p != null && p.Health.IsAlive && p.CurrentVehicle == null && !p.IsRagdolled
            && PlayerSingleton<PlayerCamera>.InstanceExists && PlayerSingleton<PlayerCamera>.Instance.ActiveUIElementCount == 0
            && Singleton<PauseMenu>.InstanceExists && !Singleton<PauseMenu>.Instance.IsPaused
            && Singleton<ViewmodelAvatar>.InstanceExists && PlayerSingleton<PlayerInventory>.InstanceExists;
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
        if (_ball == null) return;
        _sniffFrom = PlayerSingleton<PlayerCamera>.Instance.transform.InverseTransformPoint(_ball.position);
        _sniffScale = _ball.localScale;
    }

    // The ball comes up to the face and vanishes into the nose.
    private static void ToTheNose(Il2CppScheduleOne.ItemFramework.ItemSlot held)
    {
        float k = Mathf.SmoothStep(0, 1, _since / SniffSeconds);
        if (_ball != null)
        {
            Transform view = PlayerSingleton<PlayerCamera>.Instance.transform;
            _ball.position = view.TransformPoint(Vector3.Lerp(_sniffFrom, new Vector3(0f, -0.014f, 0.05f), k));
            _ball.localScale = _sniffScale * (1f - 0.6f * k);
        }
        if (_since < SniffSeconds) return;
        bool yellow = _yellow;
        Drop();
        held.ChangeQuantity(-1, false);
        _state = State.Throwing;
        _since = 0;
        Sniff.Take(yellow);
    }

    private static void ShowArms()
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
        _ball.SetParent(Singleton<ViewmodelAvatar>.Instance.RightHandContainer, false);
        Vector3 parent = _ball.parent.lossyScale;
        float wide = _miniature;
        _ball.localScale = new Vector3(wide / Mathf.Max(0.001f, parent.x), wide / Mathf.Max(0.001f, parent.y), wide / Mathf.Max(0.001f, parent.z));
        // The container sits in the palm; the ball rests on the fingers around it.
        Transform palm = _ball.parent, arm = palm.parent;
        _ball.position = palm.position + ((palm.position - arm.position).normalized * _along + PlayerSingleton<PlayerCamera>.Instance.transform.up * _above) * wide;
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
    /// <summary>Console: load, x y z, ball radius, height above the palm, way along the arm; moves the resting arm and tells where the ball is, seen from the camera.</summary>
    internal static string Arms(string[] a)
    {
        if (a.Length > 0) _restLoad = Debugging.DevConsole.Number(a, 0, 0.35f);
        if (a.Length > 3) _rest = new Vector3(Debugging.DevConsole.Number(a, 1, 0f), Debugging.DevConsole.Number(a, 2, 0f), Debugging.DevConsole.Number(a, 3, 0f));
        if (a.Length > 4) _miniature = Debugging.DevConsole.Number(a, 4, _miniature);
        if (a.Length > 5) _above = Debugging.DevConsole.Number(a, 5, _above);
        if (a.Length > 6) _along = Debugging.DevConsole.Number(a, 6, _along);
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
        return $"hands: {_state}, held {(held == null ? "nothing" : held.ItemInstance.ID + " x" + held.Quantity)}";
    }
#endif

    [HarmonyPatch(typeof(PunchController), nameof(PunchController.Update))]
    private static class FistsRest
    {
        private static bool Prefix() => !Busy;
    }
}
