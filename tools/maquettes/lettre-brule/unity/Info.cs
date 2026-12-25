using System.Linq;
using System.Text;
using Presentation;
using UnityEditor;
using UnityEngine;
public static class Info
{
    public static string Letter()
    {
        var s = new StringBuilder();
        var st = Resources.FindObjectsOfTypeAll<MessageStationStand>().First(x => x.gameObject.scene.IsValid());
        s.Append($"STAND {st.transform.position} {st.transform.eulerAngles} {st.transform.lossyScale}|");
        var env = (Transform)typeof(MessageStationStand).GetField("_envelope", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(st);
        foreach (var t in env.GetComponentsInChildren<Transform>(true))
        {
            s.Append($"T {t.name} pos {t.position} lp {t.localPosition} rot {t.eulerAngles} ls {t.localScale} wS {t.lossyScale} layer {t.gameObject.layer} :: {string.Join(",", t.GetComponents<Component>().Select(c => c.GetType().Name))}|");
            var mf = t.GetComponent<MeshFilter>();
            if (mf) { var m = mf.sharedMesh; s.Append($"   MESH {m.name} v {m.vertexCount} t {m.triangles.Length / 3} sub {m.subMeshCount} b {m.bounds} wb {t.GetComponent<Renderer>().bounds} read {m.isReadable} uv {m.uv.Min(u => u.x)}..{m.uv.Max(u => u.x)} {m.uv.Min(u => u.y)}..{m.uv.Max(u => u.y)} mats {string.Join(",", t.GetComponent<Renderer>().sharedMaterials.Select(x => x.name + ":" + x.shader.name))}|"); }
        }
        s.Append("PATH " + AssetDatabase.GetAssetPath(env.GetComponentInChildren<MeshFilter>().sharedMesh) + "|");
        foreach (var c in Resources.FindObjectsOfTypeAll<Camera>().Where(c => c.gameObject.scene.IsValid())) s.Append($"CAM {c.name} pos {c.transform.position} rot {c.transform.eulerAngles} fov {c.fieldOfView}|");
        return s.ToString().Replace("|", "\n");
    }
}
