using NUnit.Framework;
using UnityEditor;

namespace Tests.Editor
{
    /// <summary>
    /// Mac build: what macOS needs from the player settings, checked here since nobody on the team has a Mac.
    /// </summary>
    [Category("Build")]
    public class MacBuildTests
    {
        // macOS kills an app that opens the microphone (push-to-talk, Vocal menu) without an NSMicrophoneUsageDescription
        // in its Info.plist. The Mac build writes it from this setting (Player Settings › Mac › Microphone Usage
        // Description), the same serialized field as iOS's. tools/build/local_ci.py checks the built Info.plist too.
        [Test]
        public void MicrophoneUsageDescription_IsSet()
        {
            var _settings = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
            SerializedProperty _usage = _settings.FindProperty("microphoneUsageDescription");

            Assert.IsNotNull(_usage, "PlayerSettings.microphoneUsageDescription not found"); // loc-ok
            Assert.IsFalse(string.IsNullOrWhiteSpace(_usage.stringValue),
                "Microphone Usage Description is empty: macOS would close the game the first time the microphone opens."); // loc-ok
        }
    }
}
