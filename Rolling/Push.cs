using HarmonyLib;
using Il2CppScheduleOne.Tools;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Rolling;

/// <summary>
/// The local player and the balls: feet kick a small one, and both hands go to a larger one by themselves as soon as the
/// player walks against it. In front of a ball that hides the view, the camera climbs above it.
/// </summary>
internal static class Push
{
    private const float Body = 0.35f, Arm = 0.14f;
    private const string Slow = "whitechristmas ball", View = "whitechristmas ball";
    // Diameters in metres that are worth a word.
    private static readonly float[] Marks = { 1f, 1.5f, 2f, 3f, 4f, 5f, 6f, 8f, 10f, 12f, 15f, 20f };

    /// <summary>The ball that the local player has the hands on.</summary>
    internal static Roll? Ball { get; private set; }
    internal static bool Engaged => Ball != null;

    private static Vector3 _last, _walk;
    private static float _kicked, _nextLook, _idle, _slowed, _engagedAt, _lift, _phase, _nextShake;
    private static bool _bodyShown, _arms;
    private static readonly List<Roll> Passed = new();
    private static readonly Dictionary<int, float> Bodies = new();

    internal static void Tick()
    {
        var player = Player.Local;
        if (player == null || !PlayerSingleton<PlayerMovement>.InstanceExists) return;
        float dt = Mathf.Max(0.0001f, Time.deltaTime);
        Vector3 feet = player.PlayerBasePosition;
        Vector3 moved = (feet - _last) / dt;
        _last = feet;
        moved.y = 0f;
        // A teleport is no walk.
        _walk = moved.sqrMagnitude > 400f ? Vector3.zero : Vector3.Lerp(_walk, moved, 1f - Mathf.Exp(-14f * dt));

        bool can = Hands.CanUseHands() && player.ActiveSkateboard == null;
        if (Ball != null && (!can || Ball.Man != null || Ball.Id < 0)) Release();
        if (!can) return;
        Vector3 wish = PlayerSingleton<PlayerMovement>.Instance.Movement;
        wish.y = 0f;
        if (wish.sqrMagnitude < _walk.sqrMagnitude) wish = _walk;
        Vector3 aim = PlayerSingleton<PlayerCamera>.Instance.transform.forward;
        aim.y = 0f;
        aim.Normalize();

        if (Ball != null) Drive(Ball, feet, aim, wish, dt);
        foreach (var r in Rolls.Known.Values)
        {
            if (r == Ball) continue;
            Vector3 to = r.At - feet;
            float height = to.y;
            to.y = 0f;
            float reach = r.Radius + 1.2f;
            if (to.sqrMagnitude > reach * reach || height > r.Radius + 1.9f || height < -r.Radius) { Solid(r); continue; }
            float far = to.magnitude, touch = Touch(r, height);
            Vector3 way = far > 0.01f ? to / far : aim;
            if (r.Man != null) { Solid(r); if (far < touch + 0.05f && Vector3.Dot(wish, way) > 1.2f) Snowman.Lean(r.Man, way); continue; }
            if (r.Radius < Rolls.Hands)
            {
                // Feet go through a small ball; it flies off instead of being climbed.
                Through(r);
                if (far < touch + 0.1f && Vector3.Dot(wish, way) > 0.7f) Kick(r, Ahead(r, feet, wish.normalized), wish.magnitude);
                continue;
            }
            Solid(r);
            float into = Vector3.Dot(r.Velocity, -way);
            if (r.Awake && !r.Mine | into > 1f && far < touch && into > 0.8f)
            {
                // A ball that rolls over somebody shoves them along.
                PlayerSingleton<PlayerMovement>.Instance.Controller.Move(-way * Mathf.Min(touch - far, 0.3f));
                if (Time.time > _nextShake) { _nextShake = Time.time + 0.6f; Motion.Shake(feet, 0.5f + r.Radius * 0.3f, 0.3f); Sounds.PlayAny("press", 2, null, 0.7f, 0.9f); }
                continue;
            }
            if (Ball == null && Time.time > _engagedAt + 0.35f && far < touch + 0.14f && Vector3.Dot(wish, way) > 0.35f && Vector3.Dot(aim, way) > 0.45f) Engage(r, way * wish.magnitude);
        }
        if (Ball == null && _slowed != 1f) Speed(1f);
    }

    /// <summary>How far the middles of player and ball are apart when they touch, seen from above.</summary>
    private static float Touch(Roll r, float height)
    {
        float up = Mathf.Clamp(height, Body, 1.5f) - height;
        return Mathf.Sqrt(Mathf.Max(0.0004f, r.Radius * r.Radius - up * up)) + Body;
    }

    // A foot sends the ball to a spot in front of the walker, so that it stays in the way however it was hit.
    private static Vector3 Ahead(Roll r, Vector3 feet, Vector3 dir)
    {
        Vector3 way = feet + dir * 3f - r.At;
        way.y = 0f;
        return way.normalized;
    }

    private static void Kick(Roll r, Vector3 way, float speed)
    {
        if (Time.time < _kicked + 0.3f) return;
        _kicked = Time.time;
        float light = Mathf.InverseLerp(Rolls.Hands, 0.06f, r.Radius), hard = Mathf.Clamp(speed, 1f, 7f);
        Vector3 push = way * (hard * Mathf.Lerp(1.05f, 1.35f, light) + 1f) + Vector3.up * (0.7f + hard * 0.16f) * Mathf.Lerp(0.5f, 1f, light);
        push += new Vector3(way.z, 0f, -way.x) * Random.Range(-0.15f, 0.15f);
        if (!Rolls.Take(r, push)) return;
        r.Velocity = push;
        r.Awake = r.Handled = true;
        r.Rested = 0f;
        r.Held = Time.time;
        Motion.Squeeze(r, 0.2f);
        Vector3 at = r.At - way * r.Radius;
        Effects.Burst("Scoop", at, Vector3.up + way, 0.7f + r.Radius * 2f, 1.5f);
        Sounds.PlayAny("kick", 2, null, 0.6f, Mathf.Lerp(0.85f, 1.25f, light));
        PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(0.06f + hard * 0.02f, 0.1f);
    }

    // ---- the hands

    private static void Engage(Roll r, Vector3 push)
    {
        if (!Rolls.Take(r, push * 0.25f)) return;
        Ball = r;
        _engagedAt = Time.time;
        _idle = 0f;
        r.Handled = true;
        r.Awake = true;
        r.Rested = 0f;
        Through(r);
        Hands.Yield(true);
        _arms = true;
        GameMoves(false);
        // The strip starts round and not with the straight edge of its first piece.
        Snow.Tracks.Dent(r.At, r.Radius * 0.85f, 0.8f, 1f);
        Motion.Squeeze(r, 0.07f);
        Sounds.Play("pack", null, 0.6f, Mathf.Lerp(1.1f, 0.75f, Mathf.Clamp01(r.Radius)));
        PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(0.08f, 0.12f);
    }

    private static void Release()
    {
        var r = Ball;
        Ball = null;
        _engagedAt = Time.time;
        Speed(1f);
        GameMoves(true);
        if (_arms) Hands.Yield(false);
        _arms = false;
        if (PlayerSingleton<PlayerCamera>.InstanceExists) PlayerSingleton<PlayerCamera>.Instance.FoVChangeSmoother.RemoveOverride(View);
        if (r != null && r.Id >= 0) r.Held = Time.time - 0.5f;
    }

    internal static void Forget(Roll r) { if (Ball == r) Release(); Passed.Remove(r); }

    private static void Drive(Roll r, Vector3 feet, Vector3 aim, Vector3 wish, float dt)
    {
        if (!r.Mine) { Release(); return; }
        Vector3 to = r.At - feet;
        float height = to.y;
        to.y = 0f;
        float far = to.magnitude, touch = Touch(r, height), want = touch + Arm;
        Vector3 way = far > 0.01f ? to / far : aim;
        float ahead = Vector3.Dot(wish, way);
        _idle = ahead > 0.25f ? 0f : _idle + dt;
        if (far > want + 0.55f || _idle > 0.4f || Vector3.Dot(aim, way) < 0.2f || height > r.Radius + 1.6f || height < -0.5f) { Release(); return; }

        r.Held = Time.time;
        r.Awake = true;
        r.Rested = 0f;
        // The ball keeps an arm's length ahead and swings round to where the player looks. A heavy one answers slowly.
        float going = Mathf.Max(0f, Vector3.Dot(_walk, way));
        float press = Mathf.Max(0f, want - far);
        Vector3 aside = aim * far - way * far * Vector3.Dot(aim, way);
        Vector3 target = way * (Mathf.Max(going, ahead * 0.5f) + press * 7f) + aside * 2.4f * Mathf.Clamp01(going / 1.5f);
        if (far > want + 0.05f) target -= way * Mathf.Min(going, (far - want) * 4f);
        float answer = 16f / (0.6f + r.Radius * 2.2f);
        var flat = Vector3.MoveTowards(new Vector3(r.Velocity.x, 0f, r.Velocity.z), target, answer * dt);
        r.Velocity = new Vector3(flat.x, r.Velocity.y, flat.z);
        // Nobody walks into the ball; a wall behind it holds the player as well.
        if (far < touch - 0.06f) PlayerSingleton<PlayerMovement>.Instance.Controller.Move(-way * Mathf.Min(touch - 0.06f - far, 0.25f));

        float help = Time.time - r.Helped < 0.6f ? 1.35f : 1f;
        Speed(Mathf.Clamp(help / (1f + 0.42f * r.Radius), 0.34f, 1f));
        float speed = flat.magnitude, heavy = Mathf.Clamp01(r.Radius / 1.6f);
        _phase += speed * dt;
        var cam = PlayerSingleton<PlayerCamera>.Instance;
        cam.FoVChangeSmoother.AddOverride(Mathf.Clamp01(speed / 4f) * 4f, 4, View);
        // Every stride against the weight is felt.
        if (speed > 0.5f && Time.time > _nextShake) { _nextShake = Time.time + 0.32f; cam.StartCameraShake(0.03f + 0.1f * heavy, 0.3f); }
        if (Time.time < _nextLook) return;
        _nextLook = Time.time + 0.25f;
        Snowman.Hint(r);
    }

    /// <summary>Calls out a round size when the ball in the hands reaches it.</summary>
    internal static void Grew(float was, float now)
    {
        foreach (float mark in Marks)
        {
            if (was * 2f >= mark || now * 2f < mark) continue;
            Feedback.Big(mark.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " m", new Color(0.86f, 0.94f, 1f), 1.1f);
            Sounds.Play("ding", null, 0.45f, Mathf.Lerp(1.3f, 0.7f, Mathf.Clamp01(mark / 10f)));
            PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(0.2f, 0.2f);
            if (Ball == null) return;
            Motion.Squeeze(Ball, 0.12f);
            Effects.Burst("GiftShimmer", Ball.At, Vector3.up, 0.8f + now, 3f);
        }
    }

    private static void Speed(float share)
    {
        if (Mathf.Abs(share - _slowed) < 0.01f && share != 1f) return;
        _slowed = share;
        if (!PlayerSingleton<PlayerMovement>.InstanceExists) return;
        var stack = PlayerSingleton<PlayerMovement>.Instance.MoveSpeedMultiplierStack;
        if (share >= 1f) stack.Remove(Slow);
        else stack.Add(new FloatStack.StackEntry(Slow, share, FloatStack.EStackMode.Multiplicative, 50));
    }

    private static void Through(Roll r)
    {
        if (Passed.Contains(r)) return;
        Passed.Add(r);
        Physics.IgnoreCollision(PlayerSingleton<PlayerMovement>.Instance.Controller, r.Shape, true);
    }

    private static void Solid(Roll r)
    {
        if (Passed.Count == 0 || !Passed.Contains(r) || r.Radius < Rolls.Hands) return;
        // Not while the player still stands in it.
        Vector3 to = r.At - _last;
        float height = to.y;
        to.y = 0f;
        if (to.magnitude < Touch(r, height)) return;
        Passed.Remove(r);
        Physics.IgnoreCollision(PlayerSingleton<PlayerMovement>.Instance.Controller, r.Shape, false);
    }

    // ---- arms and camera, after the animations

    /// <summary>Hands of the people on their balls: everybody else's, and the own body while the camera is above it.</summary>
    internal static void LateTick()
    {
        foreach (var r in Rolls.Known.Values)
        {
            if (r.Man != null || r.Radius < Rolls.Hands) continue;
            bool mine = r.Mine;
            bool on = mine ? r == Ball && _bodyShown : Time.time - r.Held <= 0.35f;
            r.Grip = mine && !_bodyShown ? 0f : Mathf.MoveTowards(r.Grip, on ? 1f : 0f, Time.deltaTime * 4f);
            if (r.Grip <= 0f) continue;
            var who = mine ? Player.Local : Pusher(r);
            if (who == null || who.Avatar == null) continue;
            var body = who.Avatar.transform;
            var left = Arms.Of(body, -1);
            var right = Arms.Of(body, 1);
            if (left == null || right == null) continue;
            float share = Mathf.SmoothStep(0f, 1f, r.Grip);
            Vector3 feet = body.position, a = HandAt(r, feet, -1, out Vector3 leftPalm, 0.88f), b = HandAt(r, feet, 1, out Vector3 rightPalm, 0.88f);
            Vector3 forward = r.At - feet;
            forward.y = 0f;
            Arms.Bow(left, right, (a + b) * 0.5f, forward.normalized, share);
            Arms.Reach(left, a, feet + Vector3.up * 0.4f, leftPalm, share);
            Arms.Reach(right, b, feet + Vector3.up * 0.4f, rightPalm, share);
        }
    }

    /// <summary>For the console: how far the hands of another player are from the surface of the ball that player pushes.</summary>
    internal static string HandsOn(Roll r)
    {
        bool mine = r == Ball && _bodyShown;
        if (!mine && (r.Mine || Time.time - r.Held > 0.35f)) return "";
        var who = mine ? Player.Local : Pusher(r);
        if (who == null) return " hands of nobody";
        var arm = Arms.Of(who.Avatar.transform, 1);
        return arm == null ? " hands without bones" : FormattableString.Invariant($" hands {(arm.Hand.position - r.At).magnitude - r.Radius:0.00}");
    }

    internal static Player? Pusher(Roll r)
    {
        var all = Player.PlayerList;
        for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].ObjectId == r.HeldBy) return all[i];
        return null;
    }

    /// <summary>Where a hand lies on the ball, for somebody who stands behind it.</summary>
    private static Vector3 HandAt(Roll r, Vector3 feet, int side, out Vector3 inwards, float top = 0.62f)
    {
        Vector3 to = r.At - feet;
        float height = to.y;
        to.y = 0f;
        Vector3 back = -to.normalized, right = Vector3.Cross(Vector3.up, -back);
        // The hands take turns by a little, as if they went on around the ball.
        float turn = Mathf.Sin(_phase * 3.4f + (side > 0 ? 0f : Mathf.PI)) * 0.07f;
        float up = Mathf.Clamp((1.1f - height + turn) / r.Radius, -0.35f, top), wide = Mathf.Clamp(0.21f / r.Radius, 0.05f, 0.62f);
        Vector3 d = (back * Mathf.Sqrt(Mathf.Max(0.05f, 1f - up * up - wide * wide)) + Vector3.up * up + right * side * wide).normalized;
        inwards = -d;
        return r.At + d * r.Radius * 1.02f;
    }

    // The game sets the camera in its own LateUpdate; from there it climbs, and the next frame starts at the head again.
    [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.LateUpdate))]
    private static class Climb
    {
        private static bool _told;

        private static void Postfix(PlayerCamera __instance)
        {
            if (Ball == null && _lift <= 0f) return;
            try
            {
                Raise(__instance.transform);
                if (Ball == null || !_arms || _bodyShown || !Singleton<ViewmodelAvatar>.InstanceExists) return;
                Pose(Singleton<ViewmodelAvatar>.Instance);
            }
            catch (Exception e)
            {
                if (_told) return;
                _told = true;
                Core.Log.Error("rolling: camera and hands cannot follow the ball: " + e);
            }
        }
    }

    private static void Raise(Transform cam)
    {
        float want = 0f;
        if (Ball != null && Player.Local != null)
        {
            float eye = cam.position.y, top = Ball.At.y + Ball.Radius;
            want = Mathf.Max(0f, top + 0.25f + Ball.Radius * 0.3f - eye);
            if (want < 0.3f) want = 0f;
        }
        _lift = Mathf.Abs(want - _lift) < 0.004f ? want : Mathf.Lerp(_lift, want, 1f - Mathf.Exp(-3.2f * Time.deltaTime));
        if (_lift <= 0f) { ShowBody(false); return; }
        Vector3 back = -cam.forward;
        back.y = 0f;
        Vector3 off = Vector3.up * _lift + back.normalized * _lift * 0.95f;
        float free = off.magnitude;
        // A roof or a wall behind the player stops it.
        if (Physics.SphereCast(cam.position, 0.2f, off / free, out var hit, free, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore) && (Ball == null || hit.collider != Ball.Shape)) free = hit.distance;
        cam.position += off.normalized * free;
        ShowBody(free > 0.55f);
    }

    private static void ShowBody(bool shown)
    {
        if (_bodyShown == shown || Player.Local == null) return;
        _bodyShown = shown;
        Player.Local.SetThirdPersonMeshesVisibility(shown);
        if (Ball != null && _arms) Singleton<ViewmodelAvatar>.Instance.SetVisibility(!shown);
        if (Ball != null && _arms && !shown) Hands.ShowArms();
    }

    // The game's own step for these arms rests while the hands are on a ball: it would undo the pose.
    private static void GameMoves(bool on)
    {
        if (Singleton<ViewmodelAvatar>.InstanceExists) Singleton<ViewmodelAvatar>.Instance.enabled = on;
    }

    // The own arms are a miniature close to the camera, so the hands go to the place on the ball as it looks from there.
    // Shares of half the height of the view: how far the hands are from the middle at least, and how low they go.
#if DEBUG
    internal static float Spread = 0.55f, Lowest = -1.55f;
#else
    private const float Spread = 0.55f, Lowest = -1.55f;
#endif

    private static void Pose(ViewmodelAvatar arms)
    {
#if DEBUG
        _posed++;
#endif
        var view = PlayerSingleton<PlayerCamera>.Instance.transform;
        float t = Mathf.SmoothStep(0f, 1f, (Time.time - _engagedAt) / 0.22f);
        var eyes = PlayerSingleton<PlayerCamera>.Instance;
        float half = Mathf.Tan(eyes.OverlayCamera.fieldOfView * 0.5f * Mathf.Deg2Rad), narrow = half / Mathf.Tan(eyes.Camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        for (int side = -1; side <= 1; side += 2)
        {
            var arm = Arms.Of(arms.transform, side);
            if (arm == null) return;
            Vector3 seen = view.InverseTransformPoint(HandAt(Ball!, Player.Local.PlayerBasePosition, side, out Vector3 inwards));
            // The camera of the arms has a narrower view than the one of the world. A hand below its edge would look like none at all.
            seen.z = Mathf.Max(seen.z, 0.25f);
            seen.x = side * Mathf.Max(side * seen.x * narrow, Spread * half * seen.z);
            seen.y = Mathf.Max(seen.y * narrow, Lowest * half * seen.z);
            // Short arms: the hand stays on the line of sight to its place and comes as near as the arm needs.
            Vector3 shoulder = view.InverseTransformPoint(arm.Upper.position);
            float reach = arm.Length * 0.93f, a = seen.sqrMagnitude, b = Vector3.Dot(seen, shoulder), c = shoulder.sqrMagnitude - reach * reach;
            float near = (b + Mathf.Sqrt(Mathf.Max(0f, b * b - a * c))) / a;
            Vector3 at = view.TransformPoint(seen * Mathf.Min(near, arm.Length / Arms.Human));
#if DEBUG
            _wanted[side < 0 ? 0 : 1] = seen;
#endif
            Arms.Reach(arm, at, view.TransformPoint(new Vector3(side * 0.6f, -1.2f, 0f) * (arm.Length / Arms.Human)), inwards, t);
        }
    }

#if DEBUG
    private static int _posed;
    private static readonly Vector3[] _wanted = new Vector3[2];

    internal static string Describe() => $"posed {_posed}, arms {_arms}, " + $"pushing {(Ball == null ? "nothing" : "#" + Ball.Id)}, walk {_walk.magnitude:0.00} m/s, slowed to {_slowed:0.00}, camera up {_lift:0.00}, body shown {_bodyShown}, hands wanted at {_wanted[0]} {_wanted[1]}, views {PlayerSingleton<PlayerCamera>.Instance.Camera.fieldOfView:0} and {PlayerSingleton<PlayerCamera>.Instance.OverlayCamera.fieldOfView:0}"
        + (Singleton<ViewmodelAvatar>.InstanceExists ? Arms.Describe(Singleton<ViewmodelAvatar>.Instance.transform, PlayerSingleton<PlayerCamera>.Instance.transform) : "");
#endif

    internal static void End()
    {
        Release();
        _lift = 0f;
        ShowBody(false);
        Passed.Clear();
        Arms.Forget();
    }
}
