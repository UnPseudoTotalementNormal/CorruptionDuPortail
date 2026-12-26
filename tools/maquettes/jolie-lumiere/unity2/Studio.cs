// Stills of the day under its lamp: seats cats like the game does, lights the lamp (DayLamp.Apply), films with the game's
// renderer and post-processing.
public static class Studio
{
    public static readonly Vector3 Floor = new Vector3(0f, -31.93f, -.8f);
    public const float Fov = 54.5f, RestPitch = 7.34f;
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    private static readonly CatLook[] Looks =
    {
        new CatLook(0, 0, 0, 0), new CatLook(2, 2, 2, 1), new CatLook(0, 0, 0, 6), new CatLook(3, 3, 3, 2),
        new CatLook(1, 1, 1, 0), new CatLook(0, 5, 4, 6), new CatLook(2, 0, 5, 5), new CatLook(1, 4, 2, 1),
    };
    private static readonly float[] Yaw = { 0, 14, -10, 6, -4, 12, -16, 8 }, Pitch = { 0, 2, 3, -2, 2, 4, 0, 3 };

    public static GameObject Root => EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "STUDIO");
    public static GameObject RoomObject => EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "DayLamp") ?? Resources.FindObjectsOfTypeAll<DayLamp>().FirstOrDefault(x => x.gameObject.scene.IsValid())?.gameObject;
    public static DayLamp Lamp => RoomObject.GetComponent<DayLamp>();
    private static T Find<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().First(x => x.gameObject.scene.IsValid());

    /// <summary>GameScene with the room in it (put there for the stills when the scene does not have it yet).</summary>
    public static string Open()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
        QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, "PC"), true);
        if (RoomObject == null)
        {
            var lamp = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Setup.LampPath));
            lamp.name = "DayLamp";
            lamp.transform.position = Floor;
        }
        foreach (GameObject old in EditorSceneManager.GetActiveScene().GetRootGameObjects().Where(g => g.name.StartsWith("Cube"))) old.SetActive(false);
        foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene.IsValid()).ToArray())
            if (t != null && (t.name == "Floors" || t.name == "Floor" && t.parent != null && t.parent.name == "---3DScene---" || t.name == "Nightstand" || t.name == "Tablet" || t.name == "Bag3D" || t.name == "Envelope3D_Send")) t.gameObject.SetActive(false);
        foreach (Light light in Resources.FindObjectsOfTypeAll<Light>().Where(l => l.gameObject.scene.IsValid() && !l.transform.IsChildOf(RoomObject.transform))) light.enabled = false;
        // The seated floor as by day: shown, its fade past the outermost cat (SeatedSurroundings).
        var floor = Resources.FindObjectsOfTypeAll<Transform>().First(t => t.name == "SeatedFloor" && t.gameObject.scene.IsValid()).gameObject;
        floor.SetActive(true);
        Renderer wood = floor.GetComponent<Renderer>();
        wood.renderingLayerMask = DayLamp.CircleLayer; wood.receiveShadows = true;
        var copy = new Material(wood.sharedMaterial);
        copy.SetFloat("_FadeStart", 24f + 4.4f + 3f); copy.SetFloat("_FadeEnd", 24f + 4.4f + 3f + 16f);
        wood.sharedMaterial = copy;
        FloorCopy = copy;
        new GameObject("STUDIO");
        return "open";
    }

    public static Vector3 Seat(int count, int i, float radius) => Avatars.SeatRingGeometry.Compute(count, 0, i, new Vector3(0f, -20f, -.8f), Vector3.forward, radius, 180f).Position;
    public static Vector3 Eye(float radius = 24f) => Seat(4, 0, radius) + Vector3.up * (2.75f * 4.5f - 1.1f);

    private static void Clear(string name) { Transform old = Root.transform.Find(name); if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject); }

    /// <summary>The day's circle: cats on their chairs, the skip table, the side table; the big table gone.</summary>
    public static string Day(int count, float radius = 24f)
    {
        Cats(count, radius, true);
        foreach (string part in new[] { "ArtistTable", "BoardModel", "RoundTable", "DetectiveWall" }) Show(part, false);
        SkipTable(radius);
        return "day " + count;
    }

    /// <summary>The table back, nobody around it (the night's view, the lobby).</summary>
    public static string Table()
    {
        Clear("Cats"); Clear("SkipTable"); Clear("Stand");
        foreach (string part in new[] { "ArtistTable", "BoardModel", "DetectiveWall" }) Show(part, true);
        return "table";
    }

    private static void Show(string name, bool shown)
    {
        foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene.IsValid() && t.name == name).ToArray())
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true)) if (r.sharedMaterial != null && name != "BoardModel") r.enabled = shown;
    }

    public static void Cats(int count, float radius, bool chairs)
    {
        Clear("Cats");
        var cats = new GameObject("Cats").transform;
        cats.SetParent(Root.transform, false);
        for (int i = 1; i < count; i++)
        {
            Avatars.SeatPose pose = Avatars.SeatRingGeometry.Compute(count, 0, i, new Vector3(0f, -20f, -.8f), Vector3.forward, radius, 180f);
            Cat(cats, i, pose.Position, pose.Rotation, chairs);
        }
    }

    public static Transform Cat(Transform parent, int i, Vector3 at, Quaternion facing, bool chair)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Avatars/PlayerAvatar.prefab");
        AnimationClip idle = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/Cat_Animations_v2.fbx").OfType<AnimationClip>().First(c => c.name == "Idle");
        var cat = (GameObject)UnityEngine.Object.Instantiate(prefab, parent);
        cat.name = "Cat " + i;
        cat.transform.SetPositionAndRotation(at, facing);
        foreach (Transform t in cat.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Nameplate" || !chair && (t.name == "Chair" || t.name.StartsWith("Chair NB") || t.name.StartsWith("Poles"))).ToArray()) t.gameObject.SetActive(false);
        Transform visual = cat.transform.Find("CatVisual");
        visual.GetComponent<CatAppearance>().Apply(Looks[(i - 1) % (Looks.Length - 1) + 1]);
        idle.SampleAnimation(visual.gameObject, i * .61f % idle.length);
        Transform head = visual.GetComponentsInChildren<Transform>(true).First(t => t.name == "Head" && t.childCount > 0);
        head.rotation = cat.transform.rotation * Quaternion.Euler(Pitch[i % 8], Yaw[i % 8], 0f) * Quaternion.Inverse(cat.transform.rotation) * head.rotation;
        foreach (var skinned in cat.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skinned.forceMatrixRecalculationPerRender = true;
        foreach (Renderer r in cat.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= CatsInRoom ? DayLamp.CircleLayer : 0u;
        // Its own light, as CatSpotlights hangs it.
        Light template = Resources.FindObjectsOfTypeAll<Light>().First(l => l.name == "CatSpotlightTemplate" && l.gameObject.scene.IsValid());
        Vector3 eye = cat.transform.Find("Eye").position + Vector3.down * .3f;
        Pose pose = CatSpotlightPose.Compute(eye, cat.transform.forward, FaceElevation, 30f);
        Light light = UnityEngine.Object.Instantiate(template, cat.transform);
        light.name = "Face";
        light.transform.SetPositionAndRotation(pose.position, pose.rotation);
        light.intensity = FaceCandela; light.color = FaceColour; light.enabled = true;
        return cat.transform;
    }

    public static Material FloorCopy;
    public static bool CatsInRoom = true;
    public static float FaceCandela = 480f, FaceElevation = 40f;
    public static Color FaceColour = new Color(1f, .84f, .7f);

    private static void SkipTable(float radius)
    {
        Clear("SkipTable");
        Type type = typeof(DaySkipTable);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var source = Find<DaySkipTable>();
        Material M(string field) => (Material)type.GetField(field, flags).GetValue(source);
        float height = DaySkipTableLayout.TableHeight(Eye(radius).y - Floor.y, radius);
        var table = new GameObject("SkipTable");
        table.transform.SetParent(Root.transform, false);
        table.transform.position = Floor;
        table.AddComponent<MeshFilter>().sharedMesh = (Mesh)type.GetMethod("TableMesh", flags).Invoke(null, new object[] { height });
        table.AddComponent<MeshRenderer>().sharedMaterials = new[] { M("_darkMaterial"), M("_topMaterial") };
        var button = new GameObject("Button");
        button.transform.SetParent(table.transform, false);
        button.transform.localPosition = new Vector3(0f, height, 0f);
        button.AddComponent<MeshFilter>().sharedMesh = (Mesh)type.GetMethod("ButtonMesh", flags).Invoke(null, null);
        button.AddComponent<MeshRenderer>().sharedMaterials = new[] { M("_darkMaterial"), M("_buttonMaterial"), M("_carvingMaterial") };
    }

    /// <summary>The side table where it stands (its middle on the floor, the height of its top above the floor).</summary>
    public static string Stand(float x, float z, float topAboveFloor, float yaw)
    {
        Clear("Stand");
        Type type = typeof(MessageStationStand);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var source = Find<MessageStationStand>();
        T Get<T>(string field) => (T)type.GetField(field, flags).GetValue(source);
        float topLocal = Get<float>("_topLocalY"), radius = Get<float>("_topRadius");
        var station = new GameObject("Stand").transform;
        station.SetParent(Root.transform, false);
        station.SetPositionAndRotation(new Vector3(x, Floor.y + topAboveFloor - topLocal, z), Quaternion.Euler(0f, yaw, 0f));
        var stand = new GameObject("Pedestal");
        stand.transform.SetParent(station, false);
        stand.transform.localPosition = new Vector3(0f, Floor.y - station.position.y, 0f);
        stand.AddComponent<MeshFilter>().sharedMesh = (Mesh)type.GetMethod("StandMesh", flags).Invoke(null, new object[] { topAboveFloor, radius });
        stand.AddComponent<MeshRenderer>().sharedMaterials = new[] { Get<Material>("_darkMaterial"), Get<Material>("_woodMaterial") };
        void Put(GameObject model, Vector3 at, float turn)
        {
            var copy = UnityEngine.Object.Instantiate(model, station, false);
            copy.transform.localPosition = at;
            copy.transform.localRotation = Quaternion.Euler(0f, turn, 0f) * model.transform.localRotation;
        }
        Put(Get<GameObject>("_bookModel"), new Vector3(-1f, topLocal, -.6f), 190f);
        Put(Get<GameObject>("_tabletModel"), new Vector3(1.05f, topLocal, -1f), 172f);
        foreach (var (field, px, pz) in new[] { ("_bag", -.2f, 1.2f), ("_envelope", 1.2f, .9f) })
        {
            Transform original = Get<Transform>(field);
            if (original == null) continue;
            var copy = UnityEngine.Object.Instantiate(original.gameObject, station, false);
            copy.SetActive(true);
            copy.transform.localPosition = new Vector3(px, original.localPosition.y, pz);
            copy.transform.localRotation = original.localRotation;
            copy.transform.localScale = original.localScale;
        }
        return "stand";
    }

    /// <summary>"Object.property=value;…" on the room (lights by name, or a component's serialized field).</summary>
    public static void Change(GameObject root, string changes)
    {
        foreach (string change in changes.Split(';').Select(c => c.Trim()).Where(c => c.Contains("=")))
        {
            string left = change.Substring(0, change.IndexOf('=')), right = change.Substring(change.IndexOf('=') + 1);
            float[] v = right.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            string name = left.Substring(0, left.IndexOf('.')), field = left.Substring(left.IndexOf('.') + 1);
            if (name == "Face") { if (field == "intensity") FaceCandela = v[0]; else if (field == "elevation") FaceElevation = v[0]; else FaceColour = new Color(v[0], v[1], v[2]); continue; }
            if (name == "Cats") { CatsInRoom = v[0] > 0; continue; }
            if (name == "Mat")
            {
                string[] f = field.Split('.');
                var m = f[0] == "Floor" ? FloorCopy : AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Materials/DayLamp/DayLamp_{f[0]}.mat");
                if (v.Length > 1) m.SetColor(f[1], new Color(v[0], v[1], v[2])); else m.SetFloat(f[1], v[0]);
                continue;
            }
            Component target = root.GetComponent(name);
            Light light = target == null ? root.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.name == name) : null;
            if (light != null)
            {
                if (field == "intensity") light.intensity = v[0];
                else if (field == "color") light.color = new Color(v[0], v[1], v[2]);
                else if (field == "angle") light.spotAngle = v[0];
                else if (field == "inner") light.innerSpotAngle = v[0];
                else if (field == "range") light.range = v[0];
                else if (field == "position") light.transform.localPosition = new Vector3(v[0], v[1], v[2]);
                else throw new Exception(left);
                EditorUtility.SetDirty(light);
                continue;
            }
            var so = new SerializedObject(target != null ? target : throw new Exception("no " + name));
            SerializedProperty p = so.FindProperty(field) ?? throw new Exception("no " + left);
            if (p.propertyType == SerializedPropertyType.Color) p.colorValue = new Color(v[0], v[1], v[2]);
            else if (p.propertyType == SerializedPropertyType.Vector4) p.vector4Value = new Vector4(v[0], v[1], v[2], v[3]);
            else if (p.propertyType == SerializedPropertyType.Vector3) p.vector3Value = new Vector3(v[0], v[1], v[2]);
            else p.floatValue = v[0];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    public static string Style = "";

    /// <summary>One moment of the light, then the picture.</summary>
    public static void Shot(string path, Vector3 from, Quaternion look, float fov, float power, float raised, int width = 1600, int height = 900, float seconds = 40f)
    {
        Put(power, raised, seconds);
        try
        {
            LampAirFeature.IntoTextures = true;
            var holder = new GameObject("StudioCamera");
            Camera camera = holder.AddComponent<Camera>();
            var data = holder.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.volumeLayerMask = 1; data.requiresDepthTexture = true;
            camera.allowHDR = true; camera.cullingMask = ~(1 << 5 | 1 << 8 | 1 << 9 | 1 << 10); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.fieldOfView = fov; camera.nearClipPlane = .1f; camera.farClipPlane = 500f;
            camera.transform.SetPositionAndRotation(from, look);
            var target = new RenderTexture(width * 2, height * 2, 32, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear };
            camera.targetTexture = target;
            camera.Render();
            var screen = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(target, screen);
            RenderTexture.active = screen;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
            camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(holder);
            screen.Release(); UnityEngine.Object.DestroyImmediate(screen); target.Release(); UnityEngine.Object.DestroyImmediate(target);
        }
        finally { LampAirFeature.IntoTextures = false; Restore(); }
    }

    // DayLamp.Show then Apply, not public in the game. Power 0 = out.
    private static void Put(float power, float raised, float seconds)
    {
        typeof(DayLamp).GetField("_based", Any).SetValue(Lamp, false);
        typeof(DayLamp).GetMethod("Show", Any).Invoke(Lamp, new object[] { power > 0f });
        if (power > 0f) typeof(DayLamp).GetMethod("Apply", Any).Invoke(Lamp, new object[] { power, raised, seconds });
    }

    // The lights back to their own strength: the lamp reads them as its bases.
    private static void Restore()
    {
        foreach (Light light in RoomObject.GetComponentsInChildren<Light>(true))
            if (_kept.TryGetValue(light, out float kept)) light.intensity = kept;
        typeof(DayLamp).GetMethod("Show", Any).Invoke(Lamp, new object[] { false });
    }

    private static readonly Dictionary<Light, float> _kept = new Dictionary<Light, float>();

    /// <summary>These changes on the room for the next pictures, its lights' own strengths remembered.</summary>
    public static void Keep(string changes)
    {
        _kept.Clear();
        if (changes.Length > 0) Change(RoomObject, changes);
        foreach (Light light in RoomObject.GetComponentsInChildren<Light>(true)) _kept[light] = light.intensity;
    }

    /// <summary>Several settings of the seated view, one picture each: "changes|changes|…".</summary>
    public static string DaySheet(string path, string variants, float yaw, float pitch, int count, bool fresh)
    {
        try
        {
            if (fresh || Root == null || RoomObject == null) Open();
            int n = 0;
            foreach (string changes in variants.Split('|'))
            {
                Keep(changes);
                Day(count);
                Stand(-14.5f, -4.5f, 13.4f, 0f);
                Shot(path.Replace("#", (n++).ToString()), Eye(), Quaternion.Euler(RestPitch + pitch, yaw, 0f), Fov, 1f, 0f);
            }
            return n + " pictures";
        }
        catch (Exception e) { return "ERROR " + e; }
    }
}

// Where the side table stands by day.
public static class Places
{
    /// <summary>"x,ahead,top,turn" from the player's seat, per picture: at rest, then a glance at it.</summary>
    public static string Stand(string path, string places, int count, bool fresh)
    {
        try
        {
            if (fresh || Studio.Root == null || Studio.RoomObject == null) Studio.Open();
            Studio.Keep("");
            Studio.Day(count);
            Vector3 seat = Studio.Seat(4, 0, 24f);
            int n = 0;
            foreach (string place in places.Split('|'))
            {
                float[] v = place.Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Studio.Stand(seat.x + v[0], seat.z + v[1], v[2], v[3]);
                Vector3 eye = Studio.Eye();
                Studio.Shot(path.Replace("#", n + "_repos"), eye, Quaternion.Euler(Studio.RestPitch, 0f, 0f), Studio.Fov, 1f, 0f);
                Vector3 to = new Vector3(seat.x + v[0], Studio.Floor.y + v[2] + .5f, seat.z + v[1]) - eye;
                Quaternion look = Quaternion.LookRotation(to);
                Studio.Shot(path.Replace("#", n + "_regard"), eye, Quaternion.Euler(look.eulerAngles.x * .75f, Mathf.DeltaAngle(0f, look.eulerAngles.y) * .8f, 0f), Studio.Fov, 1f, 0f);
                n++;
            }
            return n + " places";
        }
        catch (Exception e) { return "ERROR " + e; }
    }
}

public static class Grid
{
    private static readonly float[] X = { -15f, -12f, -9f, 9f, 12f }, Ahead = { 4f, 7.5f, 11f, 15f, 20f }, Tops = { 13.4f, 15f, 16.4f };

    /// <summary>Every place of the side table the mockup lets it be dropped on, seen at rest and looked at. Cells first..last.</summary>
    public static string Run(string folder, int first, int last, bool fresh)
    {
        try
        {
            if (fresh || Studio.Root == null || Studio.RoomObject == null) { Studio.Open(); Studio.Day(6); }
            Studio.Keep("");
            Vector3 seat = Studio.Seat(4, 0, 24f), eye = Studio.Eye();
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            int n = 0, done = 0;
            foreach (float x in X) foreach (float ahead in Ahead) for (int top = 0; top < Tops.Length; top++)
            {
                int cell = n++;
                if (cell < first || cell > last) continue;
                Studio.Stand(seat.x + x, seat.z + ahead, Tops[top], 0f);
                Transform stand = Studio.Root.transform.Find("Stand");
                var lamp = new GameObject("DayLight");
                lamp.transform.SetParent(stand, false);
                Vector3 from = new Vector3(2f, 15f, -4f), to = new Vector3(0f, .7f, 0f);
                lamp.transform.SetLocalPositionAndRotation(from, Quaternion.LookRotation(to - from));
                Light light = lamp.AddComponent<Light>();
                light.type = LightType.Spot; light.spotAngle = 26f; light.innerSpotAngle = 8f; light.range = 30f; light.color = new Color(1f, .85f, .68f); light.intensity = 190f;
                string name = $"{x.ToString(culture)}_{ahead.ToString(culture)}_{top}.png";
                Studio.Shot($"{folder}/repos_{name}", eye, Quaternion.Euler(Studio.RestPitch, 0f, 0f), Studio.Fov, 1f, 0f, 960, 540);
                Quaternion look = Quaternion.LookRotation(new Vector3(seat.x + x, Studio.Floor.y + Tops[top] + .5f, seat.z + ahead) - eye);
                Studio.Shot($"{folder}/regard_{name}", eye, Quaternion.Euler(look.eulerAngles.x * .8f, Mathf.DeltaAngle(0f, look.eulerAngles.y) * .85f, 0f), Studio.Fov, 1f, 0f, 960, 540);
                done++;
            }
            return done + " places";
        }
        catch (Exception e) { return "ERROR " + e; }
    }
}
