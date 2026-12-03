using System;
using CorruptionDuPortail.Domain;
using Cysharp.Threading.Tasks;
using Diagnostics.Logs;
using UnityEngine;
using UnityEngine.Networking;

namespace Network
{
    /// <summary>
    /// Anti-crack: reads the oldest build allowed to run (Firestore <c>config/version</c>, public read, raised by
    /// <c>tools/build/local_ci.py</c> after each build to Main) and judges this build with <see cref="MinimumVersionGate"/>.
    /// Plain REST, no sign-in: it must work in every build, with or without the playtest logs. The Editor and autoplay
    /// runs are never blocked (their version is ProjectSettings' bundleVersion, meaningless here).
    /// </summary>
    public static class MinimumVersionCheck
    {
        private const string Url = "https://firestore.googleapis.com/v1/projects/corruption-du-portail/databases/(default)/documents/config/version";
        private const int TimeoutSeconds = 10;

        [Serializable] private sealed class StringValue { public string stringValue; }
        [Serializable] private sealed class Fields { public StringValue json; }
        [Serializable] private sealed class Document { public Fields fields; }
        [Serializable] private sealed class Payload { public string minVersion; }

        /// <summary>The last verdict, Unknown until a check ran.</summary>
        public static MinimumVersionGate.Verdict Last { get; private set; } = MinimumVersionGate.Verdict.Unknown;

        public static bool IsExempt
        {
            get
            {
                if (Application.isEditor)
                {
                    return true;
                }
                foreach (string _arg in Environment.GetCommandLineArgs())
                {
                    if (_arg.StartsWith("-autoplay", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        /// <param name="moment">Why it runs (launch, host, join, retry), for the logs.</param>
        public static async UniTask<MinimumVersionGate.Verdict> Run(string moment)
        {
            if (IsExempt)
            {
                GameLog.Info("net", "version.check.skipped", "moment", moment, "editor", Application.isEditor);
                Last = MinimumVersionGate.Verdict.Allowed;
                return Last;
            }

            float _start = Time.realtimeSinceStartup;
            string _minimum = await FetchMinimum();
            Last = MinimumVersionGate.Evaluate(Application.version, _minimum);
            GameLog.Info("net", "version.check", "moment", moment, "verdict", Last.ToString(), "version", Application.version,
                         "minimum", _minimum ?? "none", "ms", (int)((Time.realtimeSinceStartup - _start) * 1000));
            return Last;
        }

        private static async UniTask<string> FetchMinimum()
        {
            try
            {
                using UnityWebRequest _request = UnityWebRequest.Get(Url);
                _request.timeout = TimeoutSeconds;
                await _request.SendWebRequest().ToUniTask();
                if (_request.result != UnityWebRequest.Result.Success)
                {
                    GameLog.Warn("net", "version.fetch.failed", "code", _request.responseCode, "error", _request.error);
                    return null;
                }
                Document _doc = JsonUtility.FromJson<Document>(_request.downloadHandler.text);
                string _json = _doc?.fields?.json?.stringValue;
                return string.IsNullOrEmpty(_json) ? null : JsonUtility.FromJson<Payload>(_json)?.minVersion;
            }
            catch (Exception e)
            {
                // A failed request throws from ToUniTask: same outcome as an error code, blocked with a retry.
                GameLog.Warn("net", "version.fetch.failed", "error", e.GetType().Name, "message", e.Message);
                return null;
            }
        }
    }
}
