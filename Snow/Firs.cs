using DooDesch.Compat;
using Il2CppScheduleOne.Instancing;
using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>Snow on the firs: the map's instanced trees, the single ones in town, and the flat pictures far away.</summary>
internal static class Firs
{
    private static readonly List<(InstancingManager.InstanceBuffer Buffer, Material Original)> Instanced = new();
    private static readonly List<(Material Material, Texture Original, RenderTexture Frosted, Color? Tint, Color? Glow)> Pictures = new();
    private static readonly List<(MeshRenderer Renderer, Material[] Original)> Single = new();
    private static readonly Dictionary<int, Material> ByTexture = new();
    private static bool _done;
    private static float _next;
    private static int _tries;

    internal static void Begin() { _done = false; _tries = 0; _next = 0; }

    internal static void Tick()
    {
        if (_done || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 1f;
        if (!Singleton<InstancingManager>.InstanceExists || Singleton<InstancingManager>.Instance._instanceBuffers == null)
        {
            if (++_tries == 30) Core.Log.Warning("firs: the game's tree drawing did not start; distant firs stay green");
            if (_tries < 30) return;
        }
        else Forest(Singleton<InstancingManager>.Instance);
        Town();
        _done = true;
        Core.Log.Msg($"firs: snow on {Instanced.Count} tree meshes, {Pictures.Count} pictures and {Single.Count} single trees");
    }

    private static void Forest(InstancingManager manager)
    {
        var buffers = manager._instanceBuffers;
        for (int i = 0; i < buffers.Length; i++)
        {
            var b = buffers[i];
            var original = b?.Material;
            if (original == null) continue;
            string shader = original.shader.name;
            // 0.4.9 splits the old instance buffer into visible and shadow buffers with separate
            // material property blocks. The custom shader only knows the old single-buffer layout.
            // Preserve the game's rendering path on newer versions and frost its own texture instead.
            if (shader.Contains("InstancedLitBase") && GameCompat.TryGet<ComputeBuffer>(b!, out var legacy, "Buffer") && legacy != null)
            {
                var snowy = Fir(original.GetTexture("_BaseMap"), false);
                snowy.enableInstancing = true;
                snowy.EnableKeyword("WC_INSTANCED");
                snowy.SetBuffer("_Instance", legacy);
                b!.Material = snowy;
                Instanced.Add((b, original));
            }
            else if (!FrostNative(original, shader.Contains("InstancedLitBase")))
                Core.Log.Warning("firs: unknown tree material " + original.name + " with shader " + shader);
        }
    }

    private static bool FrostNative(Material original, bool mesh)
    {
        // Multiple instance buffers can share one material: frost once and restore the real original.
        if (Pictures.Any(p => p.Material == original)) return true;
        if (!original.HasProperty("_BaseMap") || original.GetTexture("_BaseMap") is not { } picture) return false;
        var frosted = Frost(picture, 1f, mesh);
        original.SetTexture("_BaseMap", frosted);
        // Neutralize the old forest tint if the shader exposes it, without assuming the new layout.
        Color? tintBefore = original.HasProperty("_TintColor") ? original.GetColor("_TintColor") : null;
        Color? glowBefore = original.HasProperty("_SSSColor") ? original.GetColor("_SSSColor") : null;
        if (tintBefore.HasValue) original.SetColor("_TintColor", new Color(0.86f, 0.9f, 0.97f));
        if (glowBefore.HasValue) original.SetColor("_SSSColor", glowBefore.Value.g * 0.25f * new Color(0.8f, 0.9f, 1f));
        Pictures.Add((original, picture, frosted, tintBefore, glowBefore));
        return true;
    }

    // Trees placed one by one, in planters and gardens.
    private static void Town()
    {
        foreach (var r in Object.FindObjectsOfType<MeshRenderer>(true))
        {
            if (r == null || !r.gameObject.name.StartsWith("tree_Pine", StringComparison.OrdinalIgnoreCase)) continue;
            var materials = r.sharedMaterials;
            var snowy = new Material[materials.Length];
            for (int i = 0; i < materials.Length; i++) snowy[i] = Shared(materials[i]);
            Single.Add((r, materials));
            r.sharedMaterials = snowy;
        }
    }

    private static Material Shared(Material original)
    {
        Texture? tex = null;
        foreach (string name in new[] { "_Albedo", "_BaseMap", "_MainTex" })
            if (original.HasProperty(name) && (tex = original.GetTexture(name)) != null) break;
        int id = tex != null ? tex.GetInstanceID() : 0;
        if (!ByTexture.TryGetValue(id, out var m)) ByTexture[id] = m = Fir(tex, true);
        return m;
    }

    /// <summary>The snowy fir material for a texture of bark and branches.</summary>
    internal static Material Fir(Texture? branches, bool sways)
    {
        var m = Bundle.Material("WhiteChristmas/Fir");
        // The shader lays its own snow, so a texture that FrostNative already painted would get it twice.
        foreach (var p in Pictures) if (p.Frosted == branches) branches = p.Original;
        if (branches != null) m.SetTexture("_BaseMap", branches);
        m.SetFloat("_Sway", sways ? 0.8f : 1f);
        return m;
    }

    // From here to the right a tree mesh's texture shows needles, left of it bark. Fir.shader splits it the same way.
    private const float NeedlesFrom = 0.667f;

    // A flat picture of a tree is painted whole. On a mesh only the needles are, or the trunks would turn white.
    private static RenderTexture Frost(Texture from, float brightness, bool mesh)
    {
        var rt = new RenderTexture(from.width, from.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
        {
            name = "WC frosted fir", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Bilinear,
            // Tree meshes repeat their texture; clamped, everything outside of 0 to 1 would smear.
            wrapMode = mesh ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
        };
        rt.Create();
        var mat = Bundle.Material("Hidden/WhiteChristmas/Frost");
        var cmd = new CommandBuffer { name = "WC frost" };
        if (mesh) cmd.Blit(from, new RenderTargetIdentifier(rt));
        cmd.SetRenderTarget(new RenderTargetIdentifier(rt));
        if (mesh) cmd.EnableScissorRect(new Rect(from.width * NeedlesFrom, 0f, from.width * (1f - NeedlesFrom), from.height));
        cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(from));
        cmd.SetGlobalVector("_WC_FrostSize", new Vector4(from.width, from.height, 0, brightness));
        cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, mat, 0, 0);
        if (mesh) cmd.DisableScissorRect();
        cmd.GenerateMips(new RenderTargetIdentifier(rt));
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
        Object.Destroy(mat);
        return rt;
    }

    internal static void End()
    {
        foreach (var (buffer, original) in Instanced) buffer.Material = original;
        foreach (var (material, original, frosted, tint, glow) in Pictures)
        {
            if (material != null)
            {
                material.SetTexture("_BaseMap", original);
                if (tint.HasValue) material.SetColor("_TintColor", tint.Value);
                if (glow.HasValue) material.SetColor("_SSSColor", glow.Value);
            }
            HeightMap.Drop(frosted);
        }
        foreach (var (renderer, original) in Single) if (renderer != null) renderer.sharedMaterials = original;
        Instanced.Clear(); Pictures.Clear(); Single.Clear(); ByTexture.Clear();
    }
}
