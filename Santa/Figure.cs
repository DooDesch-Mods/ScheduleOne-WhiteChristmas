using Il2CppFishNet;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.AvatarFramework.Animation;
using Il2CppScheduleOne.Core.Avatar;
using Il2CppScheduleOne.NPCs;
using AvatarObjectLibrary = Il2CppScheduleOne.Avatar.AvatarObjectLibrary;
using GameAvatar = Il2CppScheduleOne.AvatarFramework.Avatar;

namespace WhiteChristmas.Santa;

/// <summary>
/// Santa himself: the body, face and clothes of the game's own people, seated in the sleigh. Only the avatar of the game's
/// person is used, so he is in no register, is not saved and nothing of him goes over the network. The game's sitting
/// pose is read once; after that the arms, back and head are moved here.
/// </summary>
internal static class Figure
{
    private const string Person = "SpecialCustomerNPC", Bone = "mixamorig:";
    private const float MostTwist = 62f, MostNeck = 68f, Grip = 62f;

    private static readonly Color Red = new(0.62f, 0.03f, 0.035f), White = new(0.93f, 0.93f, 0.95f), Black = new(0.05f, 0.045f, 0.045f), Gold = new(0.95f, 0.72f, 0.28f);

    // Ids of the game's avatar objects: body and face, then clothes.
    private static readonly List<(string Id, Color Colour)> Body = new()
    {
        ("smile", Color.white),
    };
    private static readonly List<(string Id, Color Colour)> Clothes = new()
    {
        ("buttonupshirt", Red), ("collarjacket", Red), ("cargopants", Red), ("combatboots", Black), ("gloves", White), ("santahat", Red), ("smallroundglasses", Gold),
    };

    private sealed class Arm { internal Transform Upper = null!, Fore = null!, Hand = null!; }

    // Beyond 1 the bodies of the game go on growing; the trimmings are made for this belly.
    private static float _weight = 2.2f;
    private static GameAvatar? _avatar;
    private static Transform _seat = null!, _root = null!, _head = null!, _neck = null!;
    private static Transform[] _back = null!;
    private static readonly Arm[] Arms = new Arm[2];
    // Every bone with its turn in the sitting pose.
    private static readonly List<(Transform Bone, Quaternion Still)> Pose = new();

    internal static bool There => _avatar != null;

    /// <summary>The middle of the head.</summary>
    internal static Vector3 Head => There ? _head.position + _root.up * (0.11f * _root.lossyScale.y) : _seat.TransformPoint(0f, 0.85f, 0f);
    internal static Vector3 Mouth => Head + _seat.forward * 0.15f;
    internal static Vector3 Hand(int side) => There ? Arms[side < 0 ? 0 : 1].Hand.position : _seat.TransformPoint(side * 0.2f, 0.4f, 0.5f);

    /// <summary>Seats him; the origin of <paramref name="seat"/> is the middle of the cushion.</summary>
    internal static void Add(Transform seat)
    {
        End();
        _seat = seat;
        // The flight goes on without him if a game update has changed the people.
        try { Build(seat); }
        catch (Exception e) { Core.Log.Error("santa: he cannot be made from the game's people, the sleigh flies without him: " + e); End(); }
    }

    private static void Build(Transform seat)
    {
        var source = Source();
        // Under an inactive parent nothing of the copy wakes up before it is stripped.
        var holder = new GameObject("WhiteChristmas santa holder");
        holder.SetActive(false);
        holder.transform.SetParent(seat, false);
        var avatar = Object.Instantiate(source.gameObject, holder.transform).GetComponent<GameAvatar>();
        avatar.gameObject.name = "WhiteChristmas santa figure";
        avatar.gameObject.SetActive(true);
        Strip(avatar);
        _root = avatar.transform;
        _root.SetParent(seat, false);
        Object.Destroy(holder);
        _avatar = avatar;
        // The game hides people beyond 50 metres and behind the camera; he has to be seen from far away.
        avatar.CancelInvoke();
        Dress();
        Sit(avatar);
        Suit.Add(_root, Pose.Select(p => p.Bone));
    }

    private static GameAvatar Source()
    {
        var prefabs = InstanceFinder.NetworkManager?.SpawnablePrefabs ?? throw new InvalidOperationException("the game has no list of its people");
        GameAvatar? any = null;
        int count = prefabs.GetObjectCount();
        for (int i = 0; i < count; i++)
        {
            var o = prefabs.GetObject(true, i);
            // Not every person of the game knows its avatar before it is spawned.
            var avatar = o == null || o.GetComponent<NPC>() == null ? null : o.GetComponentInChildren<GameAvatar>(true);
            if (avatar == null) continue;
            if (o!.gameObject.name == Person) return avatar;
            any ??= avatar;
        }
        if (any == null) throw new InvalidOperationException($"none of the game's {count} network prefabs is a person");
        Core.Log.Warning($"santa: {Person} is missing, his body comes from {any.transform.root.name}");
        return any;
    }

    // Everything that listens, collides, makes noise or steers the bones.
    private static void Strip(GameAvatar avatar)
    {
        var parts = avatar.GetComponentsInChildren<Component>(true);
        var bones = new HashSet<int>();
        foreach (var mesh in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var b in mesh.bones) if (b != null) bones.Add(b.GetInstanceID());
        var gone = new List<GameObject>();
        foreach (var c in parts)
        {
            if (c == null) continue;
            if (c.TryCast<ParticleSystem>() == null && c.TryCast<AudioSource>() == null && c.TryCast<Canvas>() == null && c.TryCast<Collider>() == null) continue;
            if (!bones.Contains(c.transform.GetInstanceID()) && c.transform != avatar.transform) gone.Add(c.gameObject);
        }
        foreach (var g in gone) if (g != null && g.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) Object.DestroyImmediate(g);
        // A joint needs its body, so joints go first.
        foreach (var c in avatar.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(c);
        foreach (var c in avatar.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var c in avatar.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(c);
        foreach (var c in avatar.GetComponentsInChildren<Behaviour>(true))
        {
            if (c == null) continue;
            string type = c.GetIl2CppType().Name;
            if (type is "AvatarLookController" or "AvatarIKController" or "AvatarAnimation" or "AvatarFootstepDetector" or "AvatarEffects" or "AimIK" or "BipedIK" or "WorldspaceDialogueRenderer")
                Object.DestroyImmediate(c);
        }
    }

    private static void Dress()
    {
        var look = _avatar!.Appearance;
        var naked = new NakedAppearance
        {
            Height = 1.9f, Gender = 0f, Weight = _weight, SkinColor = new Color(0.9f, 0.69f, 0.6f),
            // His own eyebrows are part of the suit, as the fur of the hat covers the ones of the game.
            LeftEyebrowSettings = new EyebrowSettings(0.01f, 1f, 0f, 0f, White), RightEyebrowSettings = new EyebrowSettings(0.01f, 1f, 0f, 0f, White),
            LeftEyeSettings = new EyeSettings(Color.white, 0.8f), RightEyeSettings = new EyeSettings(Color.white, 0.8f),
            LeftEyelidSettings = new EyelidSettings(Color.white, 0f, new EyelidPosition(0.72f, 0.5f)), RightEyelidSettings = new EyelidSettings(Color.white, 0f, new EyelidPosition(0.72f, 0.5f)),
            HairColor = White,
        };
        var body = Pieces(Body);
        var objects = new Il2CppReferenceArray<SerializedAvatarObject>(body.Count);
        for (int i = 0; i < body.Count; i++) objects[i] = body[i];
        naked.AvatarObjects = objects;
        look.ApplyNakedAppearance(naked);
        look.RemoveOutfit();
        foreach (var piece in Pieces(Clothes)) look.ApplyWornObject(piece, false);
        look.RepaintLayers();
        // The clothes bring their own levels of detail.
        foreach (var lods in _avatar.GetComponentsInChildren<LODGroup>(true)) lods.ForceLOD(0);
        foreach (var r in _avatar.GetComponentsInChildren<Renderer>(true)) 
        {
            // Some clothes bring a second mesh that is only there for the shadow.
            if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) r.enabled = false;
            else r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    private static List<SerializedAvatarObject> Pieces(List<(string Id, Color Colour)> wanted)
    {
        var found = new List<SerializedAvatarObject>();
        foreach (var (id, colour) in wanted)
        {
            var o = AvatarObjectLibrary.GetAvatarObjectById(id);
            if (o == null) Core.Log.Warning("santa: the game has no " + id + ", he goes without");
            else found.Add(o.SerializeWithPrimaryColor(colour));
        }
        return found;
    }

    private static void Sit(GameAvatar avatar)
    {
        var animator = avatar.GetComponentInChildren<Animator>(true);
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.applyRootMotion = false;
        animator.SetBool(AvatarAnimationId.SITTING, true);
        animator.SetBool(AvatarAnimationId.IS_GROUNDED, true);
        // Runs the change from standing to sitting to its end.
        for (int i = 0; i < 20; i++) animator.Update(0.1f);
        animator.enabled = false;

        var bones = new Dictionary<string, Transform>();
        Pose.Clear();
        foreach (var t in animator.GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith(Bone, StringComparison.Ordinal)) continue;
            bones[t.name[Bone.Length..]] = t;
            // The fingers lie around the reins.
            if (t.name.Contains("HandIndex")) t.localRotation *= Quaternion.Euler(Grip, 0f, 0f);
            Pose.Add((t, t.localRotation));
        }
        foreach (string side in new[] { "Left", "Right" })
        {
            // The thumb closes over the rein, towards the finger.
            Vector3 finger = bones[side + "HandIndex3"].position;
            foreach (int joint in new[] { 1, 2, 3 })
            {
                Transform t = bones[side + "HandThumb" + joint], next = bones[side + "HandThumb" + (joint + 1)];
                Vector3 way = next.position - t.position;
                t.rotation = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(way, finger - t.position), 42f) * t.rotation;
                int i = Pose.FindIndex(p => p.Bone == t);
                Pose[i] = (t, t.localRotation);
            }
        }
        _back = new[] { bones["Spine"], bones["Spine1"], bones["Spine2"] };
        _neck = bones["Neck"];
        _head = bones["Head"];
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "Left" : "Right";
            Arms[i] = new Arm { Upper = bones[side + "Arm"], Fore = bones[side + "ForeArm"], Hand = bones[side + "Hand"] };
        }
        // The hips rest on the cushion, a little above its surface.
        var hips = bones["Hips"];
        Vector3 off = _root.parent.InverseTransformPoint(hips.position);
        _root.localPosition -= off - new Vector3(0f, 0.13f, -0.02f);
    }

    /// <summary>
    /// Puts him into the pose of this frame. <paramref name="yaw"/> and <paramref name="down"/> are where he looks, in
    /// degrees from straight ahead; the back follows the look by <paramref name="turn"/>, 0 to 1. The hands go to the two points.
    /// </summary>
    internal static void Move(float yaw, float down, float turn, float lean, Vector3 left, Vector3 right)
    {
        if (_avatar == null) return;
        foreach (var (bone, rest) in Pose) bone.localRotation = rest;
        Vector3 up = _root.up, across = _root.right;
        float body = Mathf.Clamp(yaw, -MostTwist, MostTwist) * turn;
        foreach (var b in _back) b.rotation = Quaternion.AngleAxis(body / 3f, up) * Quaternion.AngleAxis(lean / 3f, across) * b.rotation;
        float neck = Mathf.Clamp(yaw - body, -MostNeck, MostNeck);
        Vector3 side = Quaternion.AngleAxis(body + neck, up) * across;
        foreach (var b in new[] { _neck, _head }) b.rotation = Quaternion.AngleAxis((down - lean) / 2f, side) * Quaternion.AngleAxis(neck / 2f, up) * b.rotation;
        Reach(Arms[0], left, -1f);
        Reach(Arms[1], right, 1f);
    }

    // Bends shoulder and elbow so that the hand is at the point; the elbow hangs down and outwards.
    private static void Reach(Arm arm, Vector3 to, float side)
    {
        Vector3 from = arm.Upper.position, way = to - from;
        float a = (arm.Fore.position - from).magnitude, b = (arm.Hand.position - arm.Fore.position).magnitude;
        float d = Mathf.Clamp(way.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * 0.995f);
        way = way.normalized;
        float along = (a * a + d * d - b * b) / (2f * d), off = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        Vector3 hang = Vector3.ProjectOnPlane(-_root.up + _root.right * (side * 0.7f) - _root.forward * 0.25f, way).normalized;
        Vector3 elbow = from + way * along + hang * off;
        arm.Upper.rotation = Quaternion.FromToRotation(arm.Fore.position - from, elbow - from) * arm.Upper.rotation;
        arm.Fore.rotation = Quaternion.FromToRotation(arm.Hand.position - arm.Fore.position, from + way * d - arm.Fore.position) * arm.Fore.rotation;
    }

    /// <summary>His face for a few seconds, by the name of one of the game's emotions.</summary>
    internal static void Feel(string emotion, float seconds)
    {
        if (_avatar == null) return;
        _avatar.EmotionManager.AddEmotionOverride(emotion, "whitechristmas", seconds, 5);
    }

    internal static void End()
    {
        if (_avatar != null) Object.Destroy(_avatar.gameObject);
        _avatar = null;
        Pose.Clear();
    }

#if DEBUG
    /// <summary>Tries a piece of clothing: an id with a colour as rrggbb, or the id alone to take it off.</summary>
    internal static void Try(string id, string colour)
    {
        var list = Body.Any(p => p.Id == id) ? Body : Clothes;
        list.RemoveAll(p => p.Id == id);
        if (colour.Length == 6)
        {
            int c = Convert.ToInt32(colour, 16);
            var piece = AvatarObjectLibrary.GetAvatarObjectById(id);
            if (piece != null && piece.PrimaryType == AvatarObject.EType.Natural) list = Body;
            list.Add((id, new Color((c >> 16) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f)));
        }
        if (_avatar != null) Dress();
    }

    /// <summary>What he is made of right now: every mesh with its shapes and whether it is drawn.</summary>
    internal static string List() => _avatar == null ? "he is not there" : string.Join("\n", _avatar.GetComponentsInChildren<Renderer>(true).Select(r =>
    {
        var skin = r.TryCast<SkinnedMeshRenderer>();
        string shapes = skin == null || skin.sharedMesh == null ? "" : string.Join(", ", Enumerable.Range(0, skin.sharedMesh.blendShapeCount).Select(i => $"{skin.sharedMesh.GetBlendShapeName(i)} {skin.GetBlendShapeWeight(i):0}"));
        return $"{r.name} on {r.transform.parent.name}, {(r.enabled && r.gameObject.activeInHierarchy ? "drawn" : "off")}, {(r.sharedMaterial == null ? "no material" : r.sharedMaterial.shader.name)} {shapes}";
    }));

    internal static void Fat(float weight) { _weight = weight; if (_avatar != null) Dress(); }

    /// <summary>Writes his meshes in the pose of this frame and his bones to a file, to model the trimmings on.</summary>
    internal static string Dump(string path)
    {
        if (_avatar == null) return "he is not there";
        var text = new System.Text.StringBuilder();
        var number = System.Globalization.CultureInfo.InvariantCulture;
        int first = 1, meshes = 0;
        var seat = _root.parent;
        // Straight ahead with the hands at the reins, the trimmings are made for this pose.
        Move(0f, 0f, 0f, 0f, seat.TransformPoint(-0.17f, 0.42f, 0.52f), seat.TransformPoint(0.17f, 0.42f, 0.52f));
        foreach (var (bone, _) in Pose)
        {
            text.Append("#bone ").Append(bone.name);
            text.Append(' ').Append((bone.lossyScale.x / seat.lossyScale.x).ToString("G6", number));
            foreach (Vector3 v in new[] { seat.InverseTransformPoint(bone.position), seat.InverseTransformDirection(bone.right), seat.InverseTransformDirection(bone.up), seat.InverseTransformDirection(bone.forward) })
                for (int i = 0; i < 3; i++) text.Append(' ').Append(v[i].ToString("G6", number));
            text.Append('\n');
        }
        foreach (var r in _avatar.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || r.name.Contains("LOD") && !r.name.Contains("LOD0")) continue;
            Mesh mesh;
            var skin = r.TryCast<SkinnedMeshRenderer>();
            if (skin != null) { mesh = new Mesh(); skin.BakeMesh(mesh, true); }
            else
            {
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) { text.Append("#unreadable ").Append(r.name).Append('\n'); continue; }
                mesh = filter.sharedMesh;
            }
            text.Append("o ").Append(r.name.Replace(' ', '_')).Append('\n');
            var places = mesh.vertices;
            foreach (var v in places)
            {
                Vector3 p = seat.InverseTransformPoint(r.transform.TransformPoint(v));
                text.Append("v ").Append(p.x.ToString("G6", number)).Append(' ').Append(p.y.ToString("G6", number)).Append(' ').Append(p.z.ToString("G6", number)).Append('\n');
            }
            var index = mesh.triangles;
            for (int i = 0; i + 2 < index.Length; i += 3) text.Append("f ").Append(index[i] + first).Append(' ').Append(index[i + 1] + first).Append(' ').Append(index[i + 2] + first).Append('\n');
            first += places.Length;
            meshes++;
            if (skin != null) Object.Destroy(mesh);
        }
        File.WriteAllText(path, text.ToString());
        return $"{meshes} meshes and {Pose.Count} bones written to {path}";
    }
#endif
}
