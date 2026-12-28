using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>A build must stop on a broken shader (b41: an import cut short, magenta chains sent to the testers).</summary>
public class BuildShaderGuardTests
{
    private const string TempShader = "Assets/__BuildShaderGuardTest.shader";

    [TearDown]
    public void TearDown()
    {
        AssetDatabase.DeleteAsset(TempShader);
        LogAssert.ignoreFailingMessages = false;
    }

    [Test]
    public void EmptyShader_IsBroken_ThenHealsOnceImportedAgain()
    {
        LogAssert.ignoreFailingMessages = true;
        // What b41 had: nothing the parser can read (« unexpected $end, expecting TOK_SHADER »).
        File.WriteAllText(TempShader, string.Empty);
        AssetDatabase.ImportAsset(TempShader, ImportAssetOptions.ForceSynchronousImport);
        Assert.IsTrue(BuildShaderGuard.IsBroken(TempShader));
        CollectionAssert.Contains(BuildShaderGuard.FindBroken(), TempShader);

        File.WriteAllText(TempShader, "Shader \"Hidden/BuildShaderGuardTest\" { SubShader { Pass { } } }");
        AssetDatabase.ImportAsset(TempShader, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        Assert.IsFalse(BuildShaderGuard.IsBroken(TempShader));
    }

    [Test]
    public void CardChainShader_IsHealthy() => Assert.IsFalse(BuildShaderGuard.IsBroken("Assets/Art/Shaders/CardChain.shader"));

    [TestCase(LogType.Error, "Shader error in '': Parse error: syntax error, unexpected $end, expecting TOK_SHADER at line 1", true)]
    [TestCase(LogType.Error, "Shader error in 'Corruption/Card Chain': Internal error communicating with the shader compiler process.", true)]
    [TestCase(LogType.Warning, "Shader warning in 'Corruption/Seaweed': pow(f, e) will not work for negative f", false)]
    [TestCase(LogType.Error, "Some other build error", false)]
    public void ShaderErrors_AreToldFromTheRest(LogType type, string message, bool expected) =>
        Assert.AreEqual(expected, BuildShaderGuard.IsShaderError(type, message));
}
