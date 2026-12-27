using System.Reflection;
using Il2CppScheduleOne.Interaction;

namespace WhiteChristmas.Tree;

/// <summary>Meshes, materials and objects made in code for the tree and its parcels; all of them go with End.</summary>
internal static class Make
{
    private static readonly List<Object> Made = new();
    private static bool _reportedDefaultMessageFailure;

    internal static T Own<T>(T thing, string name) where T : Object
    {
        thing.name = "WhiteChristmas " + name;
        thing.hideFlags = HideFlags.HideAndDontSave;
        Made.Add(thing);
        return thing;
    }

    // The name carries "WhiteChristmas", which keeps the snow's height map from treating decoration as a roof.
    internal static Material Lit(string name, Color colour, float metallic, float smoothness, Texture? texture = null)
    {
        var m = Own(new Material(Shader.Find("Universal Render Pipeline/Lit")), name);
        m.SetColor("_BaseColor", colour);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        if (texture != null) m.SetTexture("_BaseMap", texture);
        return m;
    }

    internal static GameObject Node(string name, Transform parent, Vector3 at)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        return go;
    }

    internal static MeshRenderer Show(string name, Transform parent, Vector3 at, Mesh mesh, Material material, bool shadows = true)
    {
        var go = Node(name, parent, at);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        return r;
    }

    /// <summary>A trigger box the game's interaction ray finds; it blocks nobody.</summary>
    internal static InteractableObject Touch(Transform parent, Vector3 at, Vector3 size, Vector3 label, Action hovered, Action pressed)
    {
        var go = Node("touch", parent, at);
        // Unity calls Awake immediately when an InteractableObject is added to an active object.
        // On 0.4.8+ its serialized default message is a LocalizableString, not a string.
        // Prepare the component before allowing Awake to run, just as a scene prefab would.
        go.SetActive(false);
        go.layer = LayerMask.NameToLayer("Default");
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        var io = go.AddComponent<InteractableObject>();
        PrepareDefaultMessage(io);
        go.SetActive(true);
        // Keep the existing prompt recovery if another game version still disables the component.
        if (!io.enabled) io.enabled = true;
        io.Priority = 1;
        io.displayLocationPoint = Node("label", go.transform, label).transform;
        io.onHovered.AddListener(new Action(() => Guard(hovered)));
        io.onInteractStart.AddListener(new Action(() => Guard(pressed)));
        return io;
    }

    private static void PrepareDefaultMessage(InteractableObject io)
    {
        try
        {
            // IL2CPP exposes native fields through generated properties. Resolve the 0.4.8
            // field by name so game 0.4.7 (without LocalizableString) still loads this DLL.
            var property = typeof(InteractableObject).GetProperty("_defaultMessage",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (property == null || property.GetValue(io) != null) return;

            var message = Activator.CreateInstance(property.PropertyType)
                ?? throw new InvalidOperationException("could not create the default message");
            var set = property.PropertyType.GetMethod("SetNonLocalizedString", new[] { typeof(string) })
                ?? throw new MissingMethodException(property.PropertyType.FullName, "SetNonLocalizedString");
            // Prompt callbacks will set the actual translated text, as before.
            set.Invoke(message, new object[] { string.Empty });
            property.SetValue(io, message);
        }
        catch (Exception e)
        {
            // Do not make a seasonal interactable unusable on an unfamiliar game version:
            // the existing enable-after-Awake workaround remains available in Touch.
            if (!_reportedDefaultMessageFailure)
            {
                _reportedDefaultMessageFailure = true;
                Core.Log.Warning("tree: could not initialize the interaction default message before Awake: " + e.GetBaseException().Message);
            }
        }
    }

    private static void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) { Core.Log.Error("tree: an interaction failed: " + e); }
    }

    internal static Mesh Mesh(string name, List<Vector3> vertices, List<int> triangles, List<Vector2>? uv = null)
    {
        var mesh = Own(new Mesh(), name);
        mesh.vertices = vertices.ToArray();
        if (uv != null) mesh.uv = uv.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>A mesh whose normals are known, so rounded shapes stay smooth.</summary>
    internal static Mesh Mesh(string name, List<Vector3> vertices, List<int> triangles, List<Vector2> uv, List<Vector3> normals)
    {
        var mesh = Own(new Mesh(), name);
        mesh.vertices = vertices.ToArray();
        mesh.uv = uv.ToArray();
        mesh.normals = normals.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>A flat quad from four corners, clockwise as seen from the front.</summary>
    internal static void Quad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(c); v.Add(d);
        t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
    }

    internal static void Sphere(List<Vector3> v, List<int> t, Vector3 centre, float radius, int rings, int around)
    {
        int start = v.Count;
        for (int y = 0; y <= rings; y++)
            for (int x = 0; x <= around; x++)
            {
                float a = Mathf.PI * y / rings, b = Mathf.PI * 2f * x / around;
                v.Add(centre + radius * new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b)));
            }
        for (int y = 0; y < rings; y++)
            for (int x = 0; x < around; x++)
            {
                int i = start + y * (around + 1) + x, j = i + around + 1;
                t.Add(i); t.Add(i + 1); t.Add(j + 1); t.Add(i); t.Add(j + 1); t.Add(j);
            }
    }

    internal static void End()
    {
        foreach (var thing in Made) if (thing != null) Object.Destroy(thing);
        Made.Clear();
    }
}
