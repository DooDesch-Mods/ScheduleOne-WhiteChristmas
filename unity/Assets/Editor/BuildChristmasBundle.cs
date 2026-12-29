using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds shaders, materials and particle prefabs into one bundle, "whitechristmas", which the mod embeds.
/// Particles are authored here because the game's build strips most ParticleSystem setters.
/// Batch: Unity.exe -batchmode -quit -projectPath unity -executeMethod BuildChristmasBundle.Go -logFile unity/build.log
/// Output: unity/AssetBundlesOut/whitechristmas, copied to Assets/whitechristmas.
/// </summary>
public static partial class BuildChristmasBundle
{
    private const string Gen = "Assets/Generated";

    public static void Go()
    {
        try
        {
            EnsurePipeline();
            AssetDatabase.DeleteAsset(Gen);
            AssetDatabase.CreateFolder("Assets", "Generated");

            var assets = AssetDatabase.FindAssets("t:Shader", new[] { "Assets/Shaders" }).Select(AssetDatabase.GUIDToAssetPath).ToList();
            bool broken = false;
            foreach (string path in assets)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                foreach (var m in ShaderUtil.GetShaderMessages(shader))
                {
                    Debug.Log("WC_SHADER " + m.severity + " " + path + ":" + m.line + " " + m.message);
                    if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) broken = true;
                }
            }
            if (broken) { Debug.LogError("WC_FAIL shader errors"); EditorApplication.Exit(2); return; }

            var soft = Mat("PuffSoft", "WhiteChristmas/Puff", m => m.SetFloat("_Hard", 0f));
            var hard = Mat("PuffHard", "WhiteChristmas/Puff", m => m.SetFloat("_Hard", 0.8f));
            var glow = Mat("Sparkle", "WhiteChristmas/Glow", m => { m.SetFloat("_Billboard", 0f); m.SetFloat("_Intensity", 2.5f); });
            Color snow = new Color(0.95f, 0.97f, 1f);

            // A step or a small bump: a low cloud that settles.
            assets.Add(Prefab("StepPuff", root =>
            {
                Burst(root, soft, 5, 0.35f, 0.7f, 0.15f, 0.5f, 0.07f, 0.2f, A(snow, 0.35f), 0.15f, Cone(35f, 0.05f), 2.2f);
                Burst(Child(root), hard, 6, 0.25f, 0.5f, 0.5f, 1.3f, 0.008f, 0.02f, A(snow, 0.9f), 1.2f, Cone(40f, 0.05f), 1f);
            }));
            // A snowball bursting: a jet of powder, streaks that fly wide, a cloud that hangs on and slow glitter. The lumps
            // that tumble away come from the mod.
            foreach (var (name, tint) in new[] { ("BallBurst", snow), ("BallBurstYellow", new Color(0.95f, 0.8f, 0.3f)) })
                assets.Add(Prefab(name, root =>
                {
                    Burst(root, soft, 14, 0.18f, 0.42f, 2.5f, 6.5f, 0.22f, 0.5f, A(tint, 0.95f), 0.2f, Cone(38f, 0.04f), 2.8f);
                    Streaks(Burst(Child(root), hard, 34, 0.22f, 0.55f, 3.5f, 9f, 0.012f, 0.034f, A(tint, 1f), 1.6f, Cone(66f, 0.05f), 1f));
                    Burst(Child(root), soft, 9, 0.7f, 1.5f, 0.3f, 1.3f, 0.35f, 0.8f, A(tint, 0.5f), 0.04f, Cone(75f, 0.08f), 2.2f);
                    Burst(Child(root), hard, 30, 0.9f, 2f, 0.3f, 1.6f, 0.004f, 0.012f, A(Color.white, 0.95f), 0.1f, Ball(0.2f), 1f);
                }));
            // Scooping snow up.
            assets.Add(Prefab("Scoop", root =>
            {
                Burst(root, hard, 30, 0.3f, 0.7f, 0.8f, 2.8f, 0.01f, 0.04f, A(snow, 1f), 1.4f, Cone(35f, 0.08f), 1f);
                Burst(Child(root), soft, 9, 0.4f, 0.9f, 0.3f, 1.2f, 0.16f, 0.4f, A(snow, 0.7f), 0.1f, Cone(45f, 0.08f), 2f);
            }));
            // Behind a wheel; the mod drives the emission rate through Emit.
            assets.Add(Prefab("WheelSpray", root =>
            {
                Burst(root, soft, 0, 0.5f, 1.1f, 0.8f, 2.4f, 0.25f, 0.6f, A(snow, 0.4f), 0.15f, Cone(24f, 0.12f), 2.6f);
                Burst(Child(root), hard, 0, 0.3f, 0.7f, 1.5f, 4.5f, 0.012f, 0.045f, A(snow, 0.95f), 1.5f, Cone(28f, 0.12f), 1f);
            }));
            // Behind a flying snowball.
            assets.Add(Prefab("BallTrail", root =>
            {
                Along(Burst(root, hard, 0, 0.3f, 0.7f, 0.1f, 0.7f, 0.008f, 0.026f, A(snow, 0.95f), 0.7f, Ball(0.04f), 1f), 11f);
                // A thin tail of powder shows the way the ball took.
                Along(Burst(Child(root), soft, 0, 0.25f, 0.55f, 0f, 0.15f, 0.09f, 0.17f, A(snow, 0.42f), 0.02f, Ball(0.015f), 1.8f), 9f);
            }));
            // One breath in the cold: blown out for half a second, then it swells and drifts up.
            var mist = Mat("PuffBreath", "WhiteChristmas/Puff", m => { m.SetFloat("_Hard", 0f); m.SetFloat("_Lift", 0.2f); });
            assets.Add(Prefab("Breath", root =>
            {
                var ps = Burst(root, mist, 0, 1f, 1.9f, 0.55f, 1.15f, 0.16f, 0.34f, A(snow, 0.42f), -0.02f, Cone(9f, 0.01f), 4.5f);
                var e = ps.emission; e.rateOverTime = 26;
                var m = ps.main; m.duration = 0.55f; m.playOnAwake = true; m.simulationSpace = ParticleSystemSimulationSpace.Local;
            }));
            // The player's own breath. Particles of both breaths stay with their system, which the mod carries along with the body.
            assets.Add(Prefab("BreathOwn", root =>
            {
                var ps = Burst(root, mist, 0, 1f, 1.7f, 0.45f, 0.85f, 0.16f, 0.34f, A(snow, 0.36f), -0.02f, Cone(9f, 0.006f), 7f);
                var e = ps.emission; e.rateOverTime = 26;
                var m = ps.main; m.duration = 0.55f; m.playOnAwake = true; m.simulationSpace = ParticleSystemSimulationSpace.Local;
            }));
            // Warm air out of a manhole.
            assets.Add(Prefab("Steam", root =>
            {
                var ps = Burst(root, mist, 0, 2.4f, 3.8f, 0.22f, 0.45f, 0.3f, 0.6f, A(snow, 0.2f), -0.012f, Cone(8f, 0.3f), 2.8f);
                var e = ps.emission; e.rateOverTime = 6;
                var m = ps.main; m.duration = 4f; m.loop = true; m.playOnAwake = true; m.prewarm = true;
            }));
            // A gift being opened.
            assets.Add(Prefab("GiftBurst", root =>
            {
                var a = Burst(root, glow, 60, 0.6f, 1.5f, 1.5f, 4.5f, 0.03f, 0.09f, Color.white, 0.6f, Cone(38f, 0.1f), 0.3f);
                var m = a.main;
                m.startColor = new ParticleSystem.MinMaxGradient(Festive()) { mode = ParticleSystemGradientMode.RandomColor };
                Burst(Child(root), hard, 40, 1.2f, 2.4f, 1.5f, 4f, 0.02f, 0.045f, A(new Color(1f, 0.82f, 0.35f), 1f), 0.45f, Cone(50f, 0.1f), 1f);
            }));
            // Coal: black dust and splinters.
            Color soot = new Color(0.05f, 0.048f, 0.055f);
            assets.Add(Prefab("CoalBurst", root =>
            {
                Burst(root, soft, 14, 0.25f, 0.6f, 1.5f, 4.5f, 0.2f, 0.5f, A(soot, 0.9f), 0.1f, Cone(50f, 0.04f), 2.8f);
                Burst(Child(root), hard, 26, 0.4f, 0.9f, 2f, 6f, 0.015f, 0.05f, A(soot, 1f), 1.6f, Cone(65f, 0.05f), 1f);
                Burst(Child(root), soft, 8, 0.9f, 1.9f, 0.2f, 0.9f, 0.35f, 0.8f, A(soot, 0.5f), -0.03f, Cone(75f, 0.08f), 2.2f);
            }));
            assets.Add(Prefab("CoalTrail", root =>
            {
                Along(Burst(root, soft, 0, 0.35f, 0.8f, 0f, 0.2f, 0.12f, 0.24f, A(soot, 0.6f), 0f, Ball(0.02f), 2f), 7f);
            }));
            // Stardust behind the sleigh, and the smoke once the sack is torn.
            assets.Add(Prefab("SantaTrail", root =>
            {
                var ps = Burst(root, glow, 0, 1.2f, 3.2f, 0.1f, 0.8f, 0.07f, 0.24f, Color.white, 0.05f, Ball(0.25f), 0.2f);
                var m = ps.main;
                m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.2f), new Color(1f, 0.9f, 0.65f));
                m.maxParticles = 500;
                Along(ps, 4f);
            }));
            assets.Add(Prefab("SantaSmoke", root =>
            {
                var ps = Burst(root, soft, 0, 1.6f, 3.4f, 0.2f, 1f, 0.8f, 1.9f, A(new Color(0.12f, 0.115f, 0.12f), 0.75f), -0.04f, Ball(0.25f), 2.6f);
                Along(ps, 1.3f);
            }));
            // What a shell leaves in the sky.
            assets.Add(Prefab("ShellSmoke", root =>
                Burst(root, soft, 16, 3f, 6.5f, 2f, 9f, 5f, 11f, A(new Color(0.3f, 0.32f, 0.38f), 0.13f), 0.01f, Ball(2f), 2.4f)));
            // Idle shimmer over a waiting gift.
            assets.Add(Prefab("GiftShimmer", root =>
            {
                var ps = Burst(root, glow, 0, 0.8f, 1.6f, 0.05f, 0.25f, 0.02f, 0.05f, new Color(1f, 0.85f, 0.5f, 1f), -0.02f, Ball(0.3f), 0.2f);
                var e = ps.emission; e.rateOverTime = 5;
                var m = ps.main; m.loop = true; m.playOnAwake = true;
            }));

            AssetDatabase.SaveAssets();
            const string outDir = "AssetBundlesOut";
            Directory.CreateDirectory(outDir);
            var build = new AssetBundleBuild { assetBundleName = "whitechristmas", assetNames = assets.ToArray() };
            var manifest = BuildPipeline.BuildAssetBundles(outDir, new[] { build },
                BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
            string bundle = Path.Combine(outDir, "whitechristmas");
            bool ok = manifest != null && File.Exists(bundle);
            if (ok) File.Copy(bundle, "../Assets/whitechristmas", true);
            Debug.Log("WC_" + (ok ? "OK" : "FAIL") + " assets=" + assets.Count + " bytes=" + (ok ? new FileInfo(bundle).Length : -1));
            EditorApplication.Exit(ok ? 0 : 3);
        }
        catch (System.Exception e)
        {
            Debug.LogError("WC_FAIL " + e);
            EditorApplication.Exit(4);
        }
    }

    // Without a pipeline asset URP strips every variant out of the bundle.
    private static void EnsurePipeline()
    {
        const string path = "Assets/Pipeline.asset";
        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
        if (asset == null)
        {
            var data = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(data, "Assets/Renderer.asset");
            data.renderingMode = RenderingMode.Deferred;
            EditorUtility.SetDirty(data);
            asset = UniversalRenderPipelineAsset.Create(data);
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
        }
        GraphicsSettings.defaultRenderPipeline = asset;
        QualitySettings.renderPipeline = asset;
        PlayerSettings.colorSpace = ColorSpace.Linear;
    }

    private static Color A(Color c, float a) { c.a = a; return c; }

    private static Gradient Festive()
    {
        var g = new Gradient();
        g.SetKeys(new[]
        {
            new GradientColorKey(new Color(1f, 0.15f, 0.1f), 0f), new GradientColorKey(new Color(1f, 0.75f, 0.2f), 0.33f),
            new GradientColorKey(new Color(0.2f, 1f, 0.3f), 0.66f), new GradientColorKey(new Color(0.4f, 0.7f, 1f), 1f),
        }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
        return g;
    }

    private static Material Mat(string name, string shader, System.Action<Material> setup)
    {
        var m = new Material(Shader.Find(shader));
        setup(m);
        AssetDatabase.CreateAsset(m, Gen + "/" + name + ".mat");
        return m;
    }

    private static string Prefab(string name, System.Action<GameObject> fill)
    {
        var go = new GameObject(name);
        fill(go);
        string path = Gen + "/" + name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return path;
    }

    private static GameObject Child(GameObject root)
    {
        var c = new GameObject("part" + root.transform.childCount);
        c.transform.SetParent(root.transform, false);
        return c;
    }

    private static System.Action<ParticleSystem.ShapeModule> Cone(float angle, float radius) => s =>
    {
        s.shapeType = ParticleSystemShapeType.Cone; s.angle = angle; s.radius = radius;
    };

    private static System.Action<ParticleSystem.ShapeModule> Ball(float radius) => s =>
    {
        s.shapeType = ParticleSystemShapeType.Sphere; s.radius = radius;
    };

    // Fast bits are drawn out along their way.
    private static void Streaks(ParticleSystem ps)
    {
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.035f;
        r.lengthScale = 1.2f;
    }

    private static void Along(ParticleSystem ps, float perMetre)
    {
        var e = ps.emission; e.rateOverTime = 0; e.rateOverDistance = perMetre;
        var m = ps.main; m.loop = true; m.playOnAwake = true;
    }

    private static ParticleSystem Burst(GameObject go, Material mat, int count, float life0, float life1, float speed0, float speed1,
        float size0, float size1, Color colour, float gravity, System.Action<ParticleSystem.ShapeModule> shape, float grow)
    {
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 1f;
        main.loop = false;
        main.playOnAwake = count > 0;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life0, life1);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed0, speed1);
        main.startSize = new ParticleSystem.MinMaxCurve(size0, size1);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
        main.startColor = colour;
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        var em = ps.emission;
        em.rateOverTime = 0;
        em.enabled = true;
        if (count > 0) em.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
        shape(ps.shape);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.08f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0, 1) });
        col.color = g;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1f / Mathf.Max(grow, 1f), 1, Mathf.Min(grow, 1f)));
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = grow > 1.5f;
        limit.limit = 0.3f;
        limit.dampen = 0.12f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        // Puff.shader draws every particle from its random numbers and its age.
        if (mat.shader.name == "WhiteChristmas/Puff")
            r.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.StableRandomXY, ParticleSystemVertexStream.AgePercent,
            });
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }
}
