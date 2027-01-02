using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Packs the compute shaders of Debrief into the one file that goes inside Debrief.dll. Called by build-shaders.sh.</summary>
public static class Pack
{
    public static void All()
    {
        // The game runs on Direct3D or on Vulkan, whichever the player chose. A bundle only holds what is asked for here.
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false); PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12, GraphicsDeviceType.Vulkan });
        string to = Path.GetFullPath("Bundle"); Directory.CreateDirectory(to); var parts = AssetDatabase.FindAssets("t:ComputeShader").Select(AssetDatabase.GUIDToAssetPath).ToArray(); bool bad = parts.Length == 0;
        foreach (var p in parts) { var s = AssetDatabase.LoadAssetAtPath<ComputeShader>(p); foreach (var m in ShaderUtil.GetComputeShaderMessages(s)) { Debug.Log("SHADER " + p + ":" + m.line + " " + m.severity + " " + m.message); bad |= m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error; } }
        if (!bad) bad = BuildPipeline.BuildAssetBundles(to, new[] { new AssetBundleBuild { assetBundleName = "debrief.shaders", assetNames = parts } }, BuildAssetBundleOptions.ForceRebuildAssetBundle | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64) == null;
        Debug.Log(bad ? "SHADERS FAILED" : "SHADERS PACKED " + string.Join(", ", parts)); EditorApplication.Exit(bad ? 1 : 0);
    }
}
