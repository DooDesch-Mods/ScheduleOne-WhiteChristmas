using HarmonyLib;
using Il2CppScheduleOne;
using Il2CppScheduleOne.Combat;
using Il2CppScheduleOne.UI;
using MelonLoader;
using WhiteChristmas.Snow;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// The local player's hands: hold the snowball key to scoop and pack snow, longer for a bigger ball, then hold the
/// left mouse button to wind up and let go to throw. The right mouse button drops the ball.
/// </summary>
internal static class Hands
{
    private enum State { Empty, Scooping, Holding, Winding, Throwing }

    private const float ScoopSeconds = 0.42f, PackSeconds = 1.6f, WindSeconds = 0.75f, ThrowSeconds = 0.34f;
    private const float SlowThrow = 10f, FastThrow = 25f, BiggestBall = 1.8f;

    private static MelonPreferences_Entry<KeyCode> _key = null!;
    private static State _state;
    private static float _since, _wind, _size, _nextPack;
    private static Transform? _ball;
    private static PunchController? _punch;
    private static bool _packing;
    private static Vector3 _lean;

    /// <summary>While the hands are full of snow, the game's fists and items rest.</summary>
    internal static bool Busy => _state != State.Empty;
    internal static KeyCode Key => _key.Value;

    internal static void Init()
    {
        var cat = MelonPreferences.CreateCategory("WhiteChristmas", "White Christmas");
        _key = cat.CreateEntry("SnowballKey", KeyCode.G, "Snowball key", "Hold it to pick up snow.");
    }

    internal static void Begin() { _state = State.Empty; }

    internal static void Tick()
    {
        bool can = CanUseHands();
        if (_state != State.Empty && !can) { Clear(); return; }
        _since += Time.deltaTime;
        switch (_state)
        {
            case State.Empty:
                if (can && Input.GetKey(_key.Value) && !GameInput.IsTyping) TryScoop();
                break;
            case State.Scooping:
                Lean(new Vector3(0.02f, -0.34f, 0.1f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(_since / ScoopSeconds)));
                if (_since > ScoopSeconds * 0.55f && _ball == null) Form();
                if (_since >= ScoopSeconds) { _state = State.Holding; _since = 0; _packing = Input.GetKey(_key.Value); _nextPack = 0.12f; }
                break;
            case State.Holding:
                Pack();
                if (GameInput.GetButtonDown(GameInput.ButtonCode.SecondaryClick)) { Crumble(); return; }
                if (GameInput.GetButton(GameInput.ButtonCode.PrimaryClick)) { _state = State.Winding; _wind = 0; _packing = false; }
                break;
            case State.Winding:
                _wind = Mathf.Min(1f, _wind + Time.deltaTime / WindSeconds);
                SetLoad(_wind);
                Lean(Random.insideUnitSphere * 0.004f * _wind * _wind);
                if (GameInput.GetButtonDown(GameInput.ButtonCode.SecondaryClick)) { SetLoad(0); Crumble(); return; }
                if (!GameInput.GetButton(GameInput.ButtonCode.PrimaryClick)) Throw();
                break;
            case State.Throwing:
                if (_since >= ThrowSeconds) Clear();
                break;
        }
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
            if (Input.GetKeyDown(_key.Value)) Feedback.Say(DooDesch.Localization.L10n.T("No snow here"));
            return;
        }
        _state = State.Scooping;
        _since = 0;
        _size = 1f;
        PlayerSingleton<PlayerInventory>.Instance.SetEquippingEnabled(false);
        if (_punch == null) _punch = Object.FindObjectOfType<PunchController>();
        if (_punch == null) { Core.Log.Warning("snowballs: the game's fists were not found; the arms stay hidden"); }
        else if (_punch.PunchingEnabled) _punch.SetPunchingEnabled(false);
        ShowArms();
        Vector3 look = PlayerSingleton<PlayerCamera>.Instance.transform.forward;
        Vector3 spot = feet + new Vector3(look.x, 0, look.z).normalized * 0.65f;
        Tracks.Dent(spot, 0.24f, 0.9f, 0.7f);
        Effects.Burst("Scoop", spot + Vector3.up * 0.12f, Vector3.up);
        Sounds.Play("scoop", null, 0.7f, Random.Range(0.95f, 1.1f));
    }

    private static void ShowArms()
    {
        var arms = Singleton<ViewmodelAvatar>.Instance;
        arms.SetVisibility(true);
        if (_punch != null)
        {
            arms.SetAnimatorController(_punch.PunchAnimator);
            arms.SetOffset(_punch.ViewmodelAvatarOffset);
        }
        SetLoad(0.35f);
    }

    private static void Lean(Vector3 by)
    {
        _lean = by;
        Singleton<ViewmodelAvatar>.Instance.SetOffset((_punch != null ? _punch.ViewmodelAvatarOffset : Vector3.zero) + _lean);
    }

    // A held ball rests with the arm half raised; winding up goes on from there.
    private static void SetLoad(float wind)
    {
        float load = Mathf.Lerp(0.35f, 1f, wind);
        Singleton<ViewmodelAvatar>.Instance.Animator.SetFloat("Load", load);
        PlayerSingleton<PlayerCamera>.Instance.Animator.SetFloat("Load", wind);
    }

    private static void Form()
    {
        int layer = LayerMask.NameToLayer("Viewmodel");
        _ball = Effects.Lump("held snowball", layer).transform;
        _ball.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _ball.SetParent(Singleton<ViewmodelAvatar>.Instance.RightHandContainer, false);
        Resize();
        Sounds.Play("pack", null, 0.5f, 1.1f);
    }

    private static void Resize()
    {
        if (_ball == null) return;
        Vector3 parent = _ball.parent.lossyScale;
        float r = Balls.Radius * _size;
        _ball.localScale = new Vector3(r / Mathf.Max(0.001f, parent.x), r / Mathf.Max(0.001f, parent.y), r / Mathf.Max(0.001f, parent.z));
        // The container sits in the palm; the ball rests on the fingers around it.
        _ball.position = _ball.parent.position + PlayerSingleton<PlayerCamera>.Instance.transform.up * r * 0.55f;
    }

    // Keeping the key held presses more snow on.
    private static void Pack()
    {
        Lean(Vector3.MoveTowards(_lean, Vector3.zero, Time.deltaTime));
        if (!_packing) return;
        if (!Input.GetKey(_key.Value) || _size >= BiggestBall) { _packing = false; return; }
        _size = Mathf.Min(BiggestBall, _size + Time.deltaTime * (BiggestBall - 1f) / PackSeconds);
        Resize();
        _nextPack -= Time.deltaTime;
        Lean(new Vector3(0, Mathf.Sin(Time.time * 19f) * 0.008f, 0));
        if (_nextPack > 0) return;
        _nextPack = 0.36f;
        Sounds.Play("pack", null, 0.45f, Mathf.Lerp(1.25f, 0.8f, (_size - 1f) / (BiggestBall - 1f)));
    }

    private static void Throw()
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
        Balls.ThrowMine(from, velocity, _size);
        string swing = power >= 0.95f ? "Release_Heavy" : "Release_Light";
        Singleton<ViewmodelAvatar>.Instance.Animator.SetTrigger(swing);
        cam.Animator.SetTrigger(swing);
        cam.Animator.SetFloat("Load", 0f);
        Player.Local.SendPunch();
        if (_ball != null) Object.Destroy(_ball.gameObject);
        _ball = null;
        _state = State.Throwing;
        _since = 0;
    }

    private static void Crumble()
    {
        if (_ball != null)
        {
            Transform view = PlayerSingleton<PlayerCamera>.Instance.transform;
            Effects.Burst("Scoop", view.position + view.forward * 0.6f - view.up * 0.3f, Vector3.down, 0.7f);
            Sounds.PlayAny("crunch", 5, null, 0.4f, 1.2f);
        }
        Clear();
    }

    private static void Clear()
    {
        if (_state == State.Empty) return;
        _state = State.Empty;
        if (_ball != null) Object.Destroy(_ball.gameObject);
        _ball = null;
        if (Singleton<ViewmodelAvatar>.InstanceExists)
        {
            Singleton<ViewmodelAvatar>.Instance.Animator.SetFloat("Load", 0f);
            Singleton<ViewmodelAvatar>.Instance.SetVisibility(false);
        }
        if (PlayerSingleton<PlayerCamera>.InstanceExists) PlayerSingleton<PlayerCamera>.Instance.Animator.SetFloat("Load", 0f);
        if (PlayerSingleton<PlayerInventory>.InstanceExists && PlayerSingleton<PlayerInventory>.Instance.HotbarEnabled)
            PlayerSingleton<PlayerInventory>.Instance.SetEquippingEnabled(true);
    }

    internal static void End() => Clear();

    /// <summary>Console: puts a ball into the hands and throws it without any input.</summary>
    internal static void ThrowNow(float power, float size)
    {
        _wind = power; _size = Mathf.Clamp(size, 1f, BiggestBall);
        if (_punch == null) _punch = Object.FindObjectOfType<PunchController>();
        _state = State.Winding;
        ShowArms();
        Throw();
    }

    [HarmonyPatch(typeof(PunchController), nameof(PunchController.Update))]
    private static class FistsRest
    {
        private static bool Prefix() => !Busy;
    }
}
