using DooDesch.Localization;
using Il2CppScheduleOne.Interaction;
using Il2CppScheduleOne.UI;
using S1API.Building;
using S1API.Items.Buildable;
using WhiteChristmas.Snowballs;
using WhiteChristmas.Tree;

namespace WhiteChristmas.Gifts;

/// <summary>
/// The letters from gifts as items that hang on the player's own walls. They outlive the winter, so they are known and
/// readable with the snow switched off too.
/// </summary>
internal static class Letters
{
    private const float Wide = 0.3f, High = Wide * Note.High / Note.Wide;
    private const string Sheet = "WhiteChristmas letter";

    private static readonly Dictionary<string, string> Writers = new();
    private static readonly Dictionary<string, RenderTexture> Papers = new();
    private static Mesh? _sheet, _pin;
    private static Material? _pinRed;
    private static bool _written, _listening;

    internal static string IdOf(string writer) =>
        "wc_letter_" + new string(writer.ToLowerInvariant().Where(c => c < 128 && char.IsLetterOrDigit(c)).ToArray());

    internal static void Register()
    {
        if (!_listening) BuildEvents.OnBuildableItemInitialized += OnPlaced;
        _listening = true;
        foreach (string writer in Friends.Names)
        {
            string id = IdOf(writer);
            Writers[id] = writer;
            if (GiftItems.Definition(id) != null) continue;
            Forget(id);
            FurnitureCreator.CreateBuilder()
                .WithBasicInfo(id, L10n.T("Letter from {0}", writer), L10n.T("Hang it on a wall of your own."))
                .WithModel(Model(writer))
                .WithPlacement(FurniturePlacementMode.Surface)
                .WithSurfacePlacement(FurnitureSurfaceType.Wall)
                .WithBuildSound(BuildSoundType.Cardboard)
                .WithPricing(0f, 0f).WithStackLimit(1)
                .WithIcon(SnowItems.Icon("letter")).Build();
            SnowItems.KeepOutOfFilters(id);
            Core.Log.Msg("items: registered " + id);
        }
    }

    // A letter from an earlier load can still be listed with its definition destroyed. The game keeps one item per id,
    // so that entry would turn the new letter away.
    private static void Forget(string id)
    {
        var registry = Il2CppScheduleOne.Registry.Instance;
        var dead = new List<Il2CppScheduleOne.ItemFramework.ItemDefinition>();
        foreach (var entry in registry.ItemRegistry)
            if (entry.ID == id && entry.Definition == null) dead.Add(entry.Definition);
        foreach (var definition in dead) registry.RemoveFromRegistry(definition);
        if (dead.Count > 0) Core.Log.Msg($"items: removed {dead.Count} destroyed entry of {id}");
    }

    /// <summary>Writes the texts onto the papers once the game's font is there.</summary>
    internal static void Tick()
    {
        Note.Tick();
        if (_written || !Singleton<HUD>.InstanceExists) return;
        _written = true;
        foreach (var (writer, paper) in Papers)
        {
            try { Note.Draw(writer, paper); Core.Log.Msg("letters: wrote the paper of " + writer); }
            catch (Exception e) { Core.Log.Error($"letters: the paper of {writer} stays blank: {e}"); }
        }
    }

    internal static void End()
    {
        Note.End();
        _written = false;
    }

#if DEBUG
    /// <summary>Console: hangs a letter on the nearest wall of a property the player owns and looks at it.</summary>
    internal static string Hang(string writer)
    {
        var item = GiftItems.Definition(IdOf(writer))?.GetDefaultInstance(1);
        if (item == null) return "there is no letter of " + writer;
        Vector3 me = Player.Local.PlayerBasePosition;
        foreach (var wall in Object.FindObjectsOfType<Il2CppScheduleOne.Building.Surface>().OrderBy(s => (s.transform.position - me).sqrMagnitude))
        {
            if (wall.SurfaceType != Il2CppScheduleOne.Building.Surface.ESurfaceType.Wall || wall.ParentProperty == null || !wall.ParentProperty.IsOwned) continue;
            var box = wall.GetComponentInChildren<Collider>();
            if (box == null) continue;
            Vector3 out_ = wall.transform.forward, from = box.bounds.center + out_ * 2f;
            if (!box.Raycast(new Ray(from, -out_), out var hit, 4f) || Mathf.Abs(hit.normal.y) > 0.3f) continue;
            var turn = Quaternion.LookRotation(hit.normal, Vector3.up);
            var made = NetworkSingleton<Il2CppScheduleOne.Building.BuildManager>.Instance.CreateSurfaceItem(item, wall, wall.GetRelativePosition(hit.point), wall.GetRelativeRotation(turn));
            if (made == null) return "the game refused the letter";
            Vector3 eye = hit.point + hit.normal * 0.9f;
            return FormattableString.Invariant($"hung in {wall.ParentProperty.PropertyName} at {hit.point.x:0.00} {hit.point.y:0.00} {hit.point.z:0.00} eye {eye.x:0.00} {eye.y:0.00} {eye.z:0.00}");
        }
        return "no wall of an owned property was found";
    }

    /// <summary>Console: lists the letters on walls.</summary>
    internal static string Hanging() => string.Join(", ", Hung.Where(h => h.Touch != null)
        .Select(h => FormattableString.Invariant($"{IdOf(h.Writer)} at {h.Touch.transform.position.x:0.0} {h.Touch.transform.position.y:0.0} {h.Touch.transform.position.z:0.0}")));

    private static readonly List<(string Writer, InteractableObject Touch)> Hung = new();
#endif

    private static GameObject Model(string writer)
    {
        _sheet = _sheet != null ? _sheet : MakeSheet();
        _pin = _pin != null ? _pin : MakePin();
        var paper = new RenderTexture((int)Note.Wide, (int)Note.High, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
        {
            name = Sheet, hideFlags = HideFlags.HideAndDontSave, useMipMap = true, autoGenerateMips = true, anisoLevel = 4, filterMode = FilterMode.Trilinear,
        };
        paper.Create();
        Papers[writer] = paper;
        if (_pinRed == null) _pinRed = Lit(new Color(0.62f, 0.04f, 0.05f), 0.75f);
        var white = Lit(Color.white, 0.12f);
        white.SetTexture("_BaseMap", paper);

        var root = new GameObject(Sheet) { hideFlags = HideFlags.HideAndDontSave };
        root.SetActive(false);
        Show(root.transform, "sheet", _sheet, white);
        Show(root.transform, "pin", _pin, _pinRed);
        Object.DontDestroyOnLoad(root);
        return root;
    }

    private static Material Lit(Color colour, float smoothness)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = Sheet, hideFlags = HideFlags.HideAndDontSave };
        m.SetColor("_BaseColor", colour);
        m.SetFloat("_Smoothness", smoothness);
        return m;
    }

    private static void Show(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
    }

    // Paper that hangs on one pin: flat at the top, the lower corners come off the wall a little.
    private static Mesh MakeSheet()
    {
        const int n = 10;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        for (int side = 0; side < 2; side++)
            for (int y = 0; y <= n; y++)
                for (int x = 0; x <= n; x++)
                {
                    float u = x / (float)n, v = y / (float)n, down = 1f - v, out_ = Mathf.Abs(u - 0.5f) * 2f;
                    float off = 0.004f + 0.022f * down * down * (0.35f + 0.65f * out_ * out_) + (side == 0 ? 0f : -0.0012f);
                    verts.Add(new Vector3((0.5f - u) * Wide, (v - 0.5f) * High, off));
                    // The back is blank paper.
                    uvs.Add(side == 0 ? new Vector2(u, v) : new Vector2(0.5f, 0.92f));
                }
        for (int side = 0; side < 2; side++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = side * (n + 1) * (n + 1) + y * (n + 1) + x, up = i + n + 1;
                    tris.AddRange(side == 0 ? new[] { i, up, up + 1, i, up + 1, i + 1 } : new[] { i, up + 1, up, i, i + 1, up + 1 });
                }
        return Finish(verts, tris, uvs);
    }

    private static Mesh MakePin()
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        Make.Sphere(verts, tris, new Vector3(0f, High * 0.5f - 0.016f, 0.01f), 0.0085f, 8, 12);
        return Finish(verts, tris, null);
    }

    private static Mesh Finish(List<Vector3> verts, List<int> tris, List<Vector2>? uvs)
    {
        var mesh = new Mesh { name = Sheet, hideFlags = HideFlags.HideAndDontSave, vertices = verts.ToArray() };
        if (uvs != null) mesh.uv = uvs.ToArray();
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Raised for every item a player builds or a save brings back.
    private static void OnPlaced(BuildEventArgs args)
    {
        if (args.ItemId == null || !Writers.TryGetValue(args.ItemId, out string? writer) || args.GameObject == null) return;
        var sheet = args.GameObject.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.gameObject.name == "sheet" && r.GetComponent<MeshFilter>().sharedMesh == _sheet);
        if (sheet == null) { Core.Log.Warning($"letters: {args.ItemId} was hung up without its paper"); return; }
        var touch = Make.Touch(sheet.transform, new Vector3(0f, 0f, 0.02f), new Vector3(Wide, High, 0.05f), Vector3.zero, () => { }, () => Note.Show(writer, 0f));
        touch.SetMessage(L10n.T("Read"));
#if DEBUG
        Hung.Add((writer, touch));
#endif
        Core.Log.Msg($"letters: the letter of {writer} hangs at {args.GameObject.transform.position}");
    }
}
