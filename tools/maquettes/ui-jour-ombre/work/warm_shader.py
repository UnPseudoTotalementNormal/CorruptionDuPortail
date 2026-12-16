"""One-off edit of the two lit UI shader graphs (mockups ui-jour-ombre L1): the CardUiLitByDistance custom function gains
a Vector3 output "Lit" (the share of the flat UI colour, tinted by the room's warm light and darker toward the screen's
edges) that feeds the Emission multiply instead of the scalar Out; Out keeps feeding the lit (room) share."""
import json
import re
import sys
import uuid

BODY = (
    "// T19: a card far from the eye (gone into the scene, the chained player's card in front of its cat) takes a little "
    "of the room's light, enough to read as part of the scene while staying readable; the rows, by the camera, stay lit "
    "like UI.\n"
    "Out = UiLit * (1.0 - 0.12 * smoothstep(4.0, 14.0, distance(WorldPos, _WorldSpaceCameraPos)));\n"
    "// Mockups ui-jour-ombre L1 (Poyo 2026-12-16, \"a little less orange\"): the screen's UI share takes the room's warm "
    "light, brightest low in the middle of the screen (where the rows are) and darker toward its edges. Screen "
    "position from the view space (no projection flip), colours in linear space.\n"
    "float3 V = mul(UNITY_MATRIX_V, float4(WorldPos, 1.0)).xyz;\n"
    "float2 S = float2(V.x * abs(UNITY_MATRIX_P[0][0]), V.y * abs(UNITY_MATRIX_P[1][1])) / max(-V.z, 0.0001);\n"
    "float D = length((S - float2(0.0, -0.42)) / float2(1.125, 0.933));\n"
    "float3 Warm = D < 0.55\n"
    "    ? lerp(float3(1.0, 0.838, 0.672), float3(0.730, 0.515, 0.351), D / 0.55)\n"
    "    : lerp(float3(0.730, 0.515, 0.351), float3(0.216, 0.144, 0.107), saturate((D - 0.55) / 0.45));\n"
    "Lit = Out * Warm;"
)


def objects(text):
    dec = json.JSONDecoder()
    i = 0
    while True:
        while i < len(text) and text[i] in " \r\n\t":
            i += 1
        if i >= len(text):
            return
        obj, end = dec.raw_decode(text, i)
        yield obj
        i = end


def edit(path):
    text = open(path, encoding="utf-8", newline="").read()
    nl = "\r\n" if "\r\n" in text else "\n"
    objs = list(objects(text))
    by_id = {o.get("m_ObjectId"): o for o in objs}
    node = next(o for o in objs if o.get("m_FunctionName") == "CardUiLitByDistance")
    if any(by_id[s["m_Id"]].get("m_DisplayName") == "Lit" for s in node["m_Slots"]):
        print(path, "already done")
        return
    emission = next(o for o in objs if o.get("m_Name") == "SurfaceDescription.Emission")
    edges = objs[0]["m_Edges"]
    to_emission = next(e for e in edges if e["m_InputSlot"]["m_Node"]["m_Id"] == emission["m_ObjectId"])
    mul_id = to_emission["m_OutputSlot"]["m_Node"]["m_Id"]
    edge = next(e for e in edges if e["m_OutputSlot"]["m_Node"]["m_Id"] == node["m_ObjectId"]
                and e["m_InputSlot"]["m_Node"]["m_Id"] == mul_id)
    in_slot = edge["m_InputSlot"]["m_SlotId"]

    # 1. the edge into the emission multiply now leaves from slot 3 (Lit)
    pat = re.compile(
        r'("m_OutputSlot": \{\s*"m_Node": \{\s*"m_Id": "' + node["m_ObjectId"] + r'"\s*\},\s*"m_SlotId": )2'
        r'(\s*\},\s*"m_InputSlot": \{\s*"m_Node": \{\s*"m_Id": "' + mul_id + r'"\s*\},\s*"m_SlotId": ' + str(in_slot) + r')')
    text, n = pat.subn(r"\g<1>3\g<2>", text)
    assert n == 1, n

    # 2. the function body
    old_body = json.dumps(node["m_FunctionBody"], ensure_ascii=False)
    assert text.count(old_body) == 1
    text = text.replace(old_body, json.dumps(BODY, ensure_ascii=False))

    # 3. the new slot, listed on the node and declared as an object
    new_id = uuid.uuid4().hex
    out_slot = node["m_Slots"][-1]["m_Id"]
    pat = re.compile(r'(\{\s*"m_Id": "' + out_slot + r'"\s*\})(\s*\])')
    m = pat.search(text, text.find('"m_ObjectId": "' + node["m_ObjectId"] + '"'))
    assert m
    indent = re.search(r"\n([ \t]*)\{\s*\"m_Id\": \"" + out_slot, text[m.start() - 40:m.end()]).group(1)
    entry = "," + nl + indent + "{" + nl + indent + '    "m_Id": "' + new_id + '"' + nl + indent + "}"
    text = text[:m.end(1)] + entry + text[m.end(1):]
    slot = {
        "m_SGVersion": 0,
        "m_Type": "UnityEditor.ShaderGraph.Vector3MaterialSlot",
        "m_ObjectId": new_id,
        "m_Id": 3,
        "m_DisplayName": "Lit",
        "m_SlotType": 1,
        "m_Hidden": False,
        "m_ShaderOutputName": "Lit",
        "m_StageCapability": 3,
        "m_Value": {"x": 0.0, "y": 0.0, "z": 0.0},
        "m_DefaultValue": {"x": 0.0, "y": 0.0, "z": 0.0},
        "m_Labels": [],
    }
    text = text.rstrip("\r\n") + nl + nl + json.dumps(slot, indent=4).replace("\n", nl) + nl
    open(path, "w", encoding="utf-8", newline="").write(text)
    list(objects(text))  # still parses
    print(path, "ok: emission multiply", mul_id, "slot", in_slot, "new slot", new_id)


for p in sys.argv[1:]:
    edit(p)
