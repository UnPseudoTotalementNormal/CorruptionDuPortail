using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;

/// <summary>
/// No player goes out with a broken shader. Unity says « Succeeded » anyway: in b41 (2026-12-27) the PC ran out of memory,
/// the shader compiler crashed while importing CardChain.shader, Unity kept an empty shader in the Library and every
/// chained card was magenta. That bad import is never redone by itself, so the next builds would have had it too.
/// Called by <see cref="CdpBuild.Build"/>, before the player (imports) and after it (variants).
/// </summary>
public static class BuildShaderGuard
{
    /// <summary>Imports the broken shaders again (a crashed import heals), then refuses to build if one is still broken.</summary>
    public static void CheckBeforeBuild()
    {
        List<string> _broken = FindBroken();
        if (_broken.Count == 0)
        {
            Debug.Log("[BUILD] Shaders checked: none broken.");
            return;
        }

        Debug.LogWarning($"[BUILD] Broken shader(s), imported again: {string.Join(", ", _broken)}");
        foreach (string _path in _broken)
        {
            AssetDatabase.ImportAsset(_path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }
        _broken = _broken.Where(IsBroken).ToList();
        if (_broken.Count > 0)
        {
            throw new BuildFailedException($"[BUILD] Shader(s) still broken after a new import: {string.Join(", ", _broken)}");
        }
        Debug.Log("[BUILD] Shaders repaired.");
    }

    /// <summary>A shader that failed while its variants were compiled for the player: Unity counts the error, and succeeds.</summary>
    public static void CheckAfterBuild(BuildReport report)
    {
        List<string> _errors = report.steps
            .SelectMany(s => s.messages)
            .Where(m => IsShaderError(m.type, m.content))
            .Select(m => m.content.Split('\n')[0])
            .Distinct()
            .ToList();
        if (_errors.Count > 0)
        {
            throw new BuildFailedException($"[BUILD] Player built with broken shader(s), not to be shipped: {string.Join(" | ", _errors)}");
        }
    }

    /// <summary>Paths of every shader and compute shader (project and packages) that did not import properly.</summary>
    public static List<string> FindBroken() =>
        AssetDatabase.FindAssets("t:Shader").Concat(AssetDatabase.FindAssets("t:ComputeShader"))
            .Select(AssetDatabase.GUIDToAssetPath)
            .Distinct()
            .Where(IsBroken)
            .ToList();

    public static bool IsBroken(string path)
    {
        if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(ComputeShader))
        {
            var _compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(path);
            return _compute == null || ShaderUtil.GetComputeShaderMessages(_compute).Any(m => m.severity == ShaderCompilerMessageSeverity.Error);
        }
        // An import cut short leaves a shader with no name and no pass.
        var _shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
        return _shader == null || string.IsNullOrEmpty(_shader.name) || ShaderUtil.ShaderHasError(_shader);
    }

    public static bool IsShaderError(LogType type, string message) =>
        type != LogType.Log && type != LogType.Warning && message != null
        && (message.Contains("Shader error in", StringComparison.OrdinalIgnoreCase)
            || message.Contains("shader compiler", StringComparison.OrdinalIgnoreCase));
}
