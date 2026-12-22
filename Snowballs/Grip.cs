using HarmonyLib;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// Opens the right hand of the first person arms into a bowl for a snowball. The game's animations only know a fist
/// there, so the fingers and the turn of the wrist are set after each animation frame.
/// </summary>
internal static class Grip
{
    // In the space of the hand bone: fingers point along y, the palm looks along z, the thumb sits at -x.
    private static float _radius = 0.0006f, _along = 0.0007f, _height = 0.0007f, _curl = 26f, _towardsFace = 0.35f;

    private static Transform? _hand, _foreArm;
    private static readonly Transform?[] Fingers = new Transform?[3], Thumb = new Transform?[3];
    private static float _open;

    /// <summary>1 while the hand carries a ball, 0 for the pose of the game.</summary>
    internal static float Wanted;

    /// <summary>The bone that carries the ball, or null when the arms look different from what is known here.</summary>
    internal static Transform? Hand => _hand != null || Find() ? _hand : null;

    private static bool Find()
    {
        var t = Singleton<ViewmodelAvatar>.Instance.RightHandContainer;
        while (t != null && !t.name.EndsWith(":RightHand", StringComparison.Ordinal)) t = t.parent;
        if (t == null) return false;
        _hand = t;
        _foreArm = t.parent;
        Chain(t, "RightHandIndex", Fingers);
        Chain(t, "RightHandThumb", Thumb);
        return true;
    }

    private static void Chain(Transform from, string name, Transform?[] into)
    {
        var t = from;
        for (int i = 0; i < into.Length; i++)
        {
            t = t == null ? null : t.Find($"mixamorig:{name}{i + 1}");
            into[i] = t;
        }
    }

    /// <summary>Lays a ball into the bowl of the hand.</summary>
    internal static void Lay(Transform ball)
    {
        var hand = Hand;
        if (hand == null) { Core.Log.Warning("snowballs: the hand of the first person arms was not found; the ball stays hidden"); ball.gameObject.SetActive(false); return; }
        ball.SetParent(hand, false);
        ball.localPosition = new Vector3(0f, _along, _height);
        ball.localScale = Vector3.one * _radius;
    }

    private static void Pose()
    {
        _open = Mathf.MoveTowards(_open, Wanted, Time.deltaTime * (Wanted > _open ? 9f : 5f));
        if (_open <= 0f || Hand == null || _foreArm == null) return;
        var view = PlayerSingleton<PlayerCamera>.Instance.transform;
        Vector3 up = view.up - view.forward * _towardsFace;
        // The palm turns up; the lower arm takes half of the way, so that the wrist does not wring.
        Turn(_foreArm, up, 0.5f * _open);
        Turn(_hand!, up, _open);
        for (int i = 0; i < 3; i++)
        {
            Bend(Fingers[i], Quaternion.Euler(_curl * (i == 0 ? 0.7f : 1.1f), 0f, 0f));
            Bend(Thumb[i], Quaternion.Euler(0f, 0f, i == 0 ? 42f : 0f) * Quaternion.Euler(_curl * (i == 0 ? 0.9f : 0.7f), 0f, 0f));
        }
    }

    private static void Turn(Transform bone, Vector3 up, float share)
    {
        Vector3 axis = bone.up;
        float angle = Vector3.SignedAngle(_hand!.forward, Vector3.ProjectOnPlane(up, _hand.up), _hand.up);
        bone.Rotate(axis, angle * share, Space.World);
    }

    private static void Bend(Transform? bone, Quaternion to)
    {
        if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, to, _open);
    }

#if DEBUG
    /// <summary>Console: ball radius, way along the hand, height above the palm (all in 1/10000), bend of the fingers in degrees, tilt towards the face.</summary>
    internal static void Tune(string[] a, int from)
    {
        float Of(int i, float was, float unit) => a.Length > from + i ? Debugging.DevConsole.Number(a, from + i, was / unit) * unit : was;
        _radius = Of(0, _radius, 0.0001f);
        _along = Of(1, _along, 0.0001f);
        _height = Of(2, _height, 0.0001f);
        _curl = Of(3, _curl, 1f);
        _towardsFace = Of(4, _towardsFace, 1f);
    }
#endif

    // The arms move the shoulders in their own LateUpdate; the hand follows after that.
    [HarmonyPatch(typeof(ViewmodelAvatar), nameof(ViewmodelAvatar.LateUpdate))]
    private static class AfterAnimation
    {
        private static bool _told;

        private static void Postfix()
        {
            try { Pose(); }
            catch (Exception e)
            {
                if (_told) return;
                _told = true;
                Core.Log.Error($"snowballs: the hand could not be opened: {e}");
            }
        }
    }
}
