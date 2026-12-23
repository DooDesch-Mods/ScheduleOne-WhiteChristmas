using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the glitter of Santa's sleigh into a bundle of its own, "santafx", so the big bundle stays as it is.
/// Batch: unity/build.ps1 -Santa. Output: Assets/santafx.
/// </summary>
public static partial class BuildChristmasBundle
{
    public static void GoSanta()
    {
        try
        {
            EnsurePipeline();
            const string shader = "Assets/Shaders/Stardust.shader";
            AssetDatabase.ImportAsset(shader, ImportAssetOptions.ForceUpdate);
            foreach (var m in ShaderUtil.GetShaderMessages(AssetDatabase.LoadAssetAtPath<Shader>(shader)))
            {
                Debug.Log("WC_SHADER " + m.severity + " " + shader + ":" + m.line + " " + m.message);
                if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) { EditorApplication.Exit(2); return; }
            }
            var star = Mat("Stardust", "WhiteChristmas/Stardust", m => { m.SetFloat("_Intensity", 3.2f); m.SetFloat("_Rays", 0.9f); });
            var fine = Mat("StardustFine", "WhiteChristmas/Stardust", m => { m.SetFloat("_Intensity", 2.6f); m.SetFloat("_Rays", 0.25f); m.SetFloat("_Pace", 11f); });
            var haze = Mat("StardustHaze", "WhiteChristmas/Stardust", m => { m.SetFloat("_Intensity", 0.5f); m.SetFloat("_Haze", 1f); });
            Color gold = new Color(1f, 0.62f, 0.2f), pale = new Color(1f, 0.92f, 0.7f), ice = new Color(0.7f, 0.86f, 1f);

            var assets = new List<string> { shader };
            // Behind a runner: a dense stream of fine gold, single stars that flash, and a warm shine around it all.
            assets.Add(Prefab("SleighDust", root =>
            {
                Dust(root, fine, 22f, 1.2f, 3.4f, 0.1f, 0.55f, 0.05f, 0.13f, gold, pale, 0.1f, 0.1f, 1600);
                Dust(Child(root), star, 2.6f, 0.9f, 2.4f, 0.1f, 0.7f, 0.28f, 0.75f, pale, ice, 0.06f, 0.2f, 260);
                Dust(Child(root), haze, 1.6f, 0.9f, 2f, 0f, 0.15f, 0.9f, 1.9f, gold, gold, 0f, 0.1f, 180);
            }));
            // Under the hooves of a reindeer.
            assets.Add(Prefab("HoofDust", root =>
            {
                Dust(root, fine, 5f, 0.5f, 1.5f, 0.1f, 0.5f, 0.04f, 0.11f, ice, pale, 0.12f, 0.35f, 220);
                Dust(Child(root), star, 0.45f, 0.6f, 1.4f, 0.1f, 0.4f, 0.18f, 0.42f, pale, ice, 0.06f, 0.4f, 40);
            }));

            AssetDatabase.SaveAssets();
            const string outDir = "AssetBundlesOut";
            Directory.CreateDirectory(outDir);
            var build = new AssetBundleBuild { assetBundleName = "santafx", assetNames = assets.ToArray() };
            var manifest = BuildPipeline.BuildAssetBundles(outDir, new[] { build }, BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
            string bundle = Path.Combine(outDir, "santafx");
            bool ok = manifest != null && File.Exists(bundle);
            if (ok) File.Copy(bundle, "../Assets/santafx", true);
            Debug.Log("WC_" + (ok ? "OK" : "FAIL") + " santafx bytes=" + (ok ? new FileInfo(bundle).Length : -1));
            EditorApplication.Exit(ok ? 0 : 3);
        }
        catch (System.Exception e)
        {
            Debug.LogError("WC_FAIL " + e);
            EditorApplication.Exit(4);
        }
    }

    // Glitter that is left hanging along the way of its parent and sinks slowly.
    private static void Dust(GameObject go, Material mat, float perMetre, float life0, float life1, float speed0, float speed1, float size0, float size1,
        Color from, Color to, float gravity, float radius, int most)
    {
        var ps = Burst(go, mat, 0, life0, life1, speed0, speed1, size0, size1, Color.white, gravity * 0.1f, Ball(radius), 0.6f);
        Along(ps, perMetre);
        var main = ps.main;
        main.startColor = new ParticleSystem.MinMaxGradient(from, to);
        main.maxParticles = most;
        main.startRotation = mat.GetFloat("_Rays") > 0.5f ? new ParticleSystem.MinMaxCurve(-0.25f, 0.25f) : new ParticleSystem.MinMaxCurve(0f, 6.28f);
        go.GetComponent<ParticleSystemRenderer>().SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV,
            ParticleSystemVertexStream.StableRandomXY, ParticleSystemVertexStream.AgePercent,
        });
    }
}
