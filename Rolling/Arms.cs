namespace WhiteChristmas.Rolling;

/// <summary>Bends an arm of a game body so that its hand lies flat on a place, after the animation of the frame.</summary>
internal static class Arms
{
    /// <summary>Metres from the shoulder to the wrist of a person.</summary>
    internal const float Human = 0.56f;

    internal sealed class Arm
    {
        internal Transform Upper = null!, Fore = null!, Hand = null!;
        internal readonly List<Transform> Fingers = new();
        /// <summary>From the chest down to the waist.</summary>
        internal readonly List<Transform> Spine = new();
        internal int Side;
        internal float Length => (Fore.position - Upper.position).magnitude + (Hand.position - Fore.position).magnitude;
    }

    private static readonly Dictionary<(int Body, int Side), Arm?> Known = new();

    /// <summary>The arm of a body, -1 for the left one, or null with one line in the log when the skeleton is a different one.</summary>
    internal static Arm? Of(Transform body, int side)
    {
        var key = (body.GetInstanceID(), side);
        if (Known.TryGetValue(key, out var arm) && (arm == null || arm.Hand != null)) return arm;
        string name = side < 0 ? ":LeftHand" : ":RightHand";
        Transform? hand = null;
        foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (t.name.EndsWith(name, StringComparison.Ordinal)) { hand = t; break; }
        if (hand == null || hand.parent == null || hand.parent.parent == null)
        {
            Core.Log.Warning($"rolling: {body.name} has no bone {name}, that hand stays off the ball");
            return Known[key] = null;
        }
        arm = new Arm { Hand = hand, Fore = hand.parent, Upper = hand.parent.parent, Side = side };
        foreach (var t in hand.GetComponentsInChildren<Transform>(true)) if (t != hand && t.name.Contains("mixamorig") && !t.name.Contains("Thumb") && !t.name.EndsWith("4")) arm.Fingers.Add(t);
        for (var t = arm.Upper.parent; t != null && t != body; t = t.parent) if (t.name.Contains("Spine")) arm.Spine.Add(t);
        return Known[key] = arm;
    }

    /// <summary>Bends the back forwards and brings the body closer, only as far as the arms need to reach a place.</summary>
    internal static void Bow(Arm left, Arm right, Vector3 at, Vector3 forward, float share)
    {
        if (share <= 0f || right.Spine.Count == 0) return;
        var axis = Vector3.Cross(Vector3.up, forward);
        var spine = right.Spine;
        for (int i = 0; i < spine.Count; i++) Straight[i] = spine[i].rotation;
        float Far() => ((left.Upper.position + right.Upper.position) * 0.5f - at).magnitude;
        // Every joint takes its part, the lowest one first, so the back is round.
        void Turned(float angle)
        {
            for (int i = spine.Count - 1; i >= 0; i--) spine[i].rotation = Quaternion.AngleAxis(angle * (spine.Count - i) / spine.Count, axis) * Straight[i];
        }
        float reach = right.Length * 0.9f, best = Far(), bow = 0f;
        for (float a = 6f; best > reach && a <= 108f; a += 6f)
        {
            Turned(a);
            float far = Far();
            if (far < best) { best = far; bow = a; }
        }
        Turned(bow * share);
        // Still too far away: the whole body comes closer. Its feet are in the snow, so it may also go down a little.
        var hips = spine[^1].parent;
        if (best <= reach || hips == null) return;
        Vector3 closer = (at - (left.Upper.position + right.Upper.position) * 0.5f).normalized * Mathf.Min(best - reach, 0.35f);
        closer.y = Mathf.Max(closer.y, -0.12f);
        hips.position += closer * share;
    }

    private static readonly Quaternion[] Straight = new Quaternion[8];

    /// <summary>Lays the hand at a place with its palm towards <paramref name="palm"/>; the elbow points to <paramref name="elbow"/>.</summary>
    internal static void Reach(Arm arm, Vector3 at, Vector3 elbow, Vector3 palm, float share)
    {
        if (share <= 0f) return;
        Vector3 shoulder = arm.Upper.position;
        float a = (arm.Fore.position - shoulder).magnitude, b = (arm.Hand.position - arm.Fore.position).magnitude;
        // The middle of the hand comes to the place, so the wrist stays below it and a little above the snow.
        Vector3 fingers = Vector3.ProjectOnPlane(Vector3.up + Vector3.Cross(Vector3.up, palm) * arm.Side * 0.22f, palm).normalized;
        Vector3 way = at - (palm * 0.05f + fingers * 0.17f) * (a + b) - shoulder;
        float far = Mathf.Clamp(way.magnitude, Mathf.Abs(a - b) + 0.001f * a, (a + b) * 0.995f);
        way.Normalize();
        Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, way).normalized;
        float along = (a * a - b * b + far * far) / (2f * far), beside = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        Turn(arm.Upper, arm.Fore, shoulder + way * along + bend * beside, share);
        Turn(arm.Fore, arm.Hand, shoulder + way * far, share);

        // In the space of the hand the fingers point along y and the palm looks along z.
        arm.Hand.rotation = Quaternion.Slerp(arm.Hand.rotation, Quaternion.LookRotation(palm, fingers), share);
        foreach (var f in arm.Fingers) if (f != null) f.localRotation = Quaternion.Slerp(f.localRotation, Quaternion.Euler(9f, 0f, 0f), share);
    }

    private static void Turn(Transform bone, Transform end, Vector3 to, float share)
    {
        var turn = Quaternion.FromToRotation(end.position - bone.position, to - bone.position);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, share) * bone.rotation;
    }

#if DEBUG
    internal static string Describe(Transform body, Transform view)
    {
        string text = "";
        for (int side = -1; side <= 1; side += 2)
        {
            var arm = Of(body, side);
            if (arm == null) { text += "\nno arm " + side; continue; }
            string At(Transform t) { var p = view.InverseTransformPoint(t.position); return FormattableString.Invariant($"{p.x:0.000} {p.y:0.000} {p.z:0.000}"); }
            text += FormattableString.Invariant($"\narm {side}: {arm.Upper.name} {At(arm.Upper)} | {arm.Fore.name} {At(arm.Fore)} | {arm.Hand.name} {At(arm.Hand)} | length {arm.Length:0.0000} | {arm.Fingers.Count} fingers");
        }
        return text;
    }
#endif

    internal static void Forget() => Known.Clear();
}
