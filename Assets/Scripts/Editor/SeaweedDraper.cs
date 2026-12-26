using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Board.UI.PowerBar.EditorTools
{
    /// <summary>
    /// Drapes Ugës's seaweed on every power object (maquettes objets-animes v1, H1; Poyo: « là ça a l'air posé sur l'objet
    /// sans prendre en compte l'objet, ça traverse même l'objet des fois »). Each strand is a small cloth dropped on the
    /// object in its pose on the table: it falls, meets the object's real triangles and the strands already there, grips,
    /// folds over the edges and hangs. The result is a mesh saved next to the models, hidden in the object's prefab
    /// (<see cref="SeaweedStrands"/>); for each of its points it also says how free it is, which is all the shader may move.
    /// Run by Tools > Props > Rebuild assets, or alone. Same input, same strands.
    /// </summary>
    public static class SeaweedDraper
    {
        public const string MeshesDir = "Assets/Art/Models/Props/Seaweed";
        public const string ChildName = "Seaweed";
        private const string PrefabsDir = "Assets/Prefabs/PowersBar/3DModels";

        private const int Columns = 5;       // of the cloth, across the strand
        private const float Spacing = 0.075f; // between two rows of the cloth
        private const int Refine = 3;         // the saved mesh: this many times finer each way
        private const float Thickness = 0.040f; // the cloth keeps this far from the object
        private const float SavedGap = 0.022f;  // and the saved mesh at least this far
        private const float Floor = 0.02f;
        private const int Steps = 520;
        private const int Passes = 7;
        private const float LongestMove = 0.018f; // per pass: under the thickness, so nothing ever jumps through the object

        private struct Strand
        {
            /// <summary>Around the vertical (0 = left to right), and how far from the object's middle, across the strand and along it.</summary>
            public float Angle, Across, Along;
            public float Length, Width;
        }

        private sealed class Plan
        {
            public string Body = "";      // the part that carries them ("" = the root)
            public string[] Only;         // drape on these renderers only (null = all)
            public bool Floats;           // no table under it
            public Strand[] Strands;
        }

        private static Strand S(float _angle, float _across, float _length, float _width, float _along = 0f) =>
            new Strand { Angle = _angle, Across = _across, Length = _length, Width = _width, Along = _along };

        // Two or three strands per object, laid where they keep what it is readable: eyes, faces and handles stay clear.
        private static readonly Dictionary<string, Plan> Plans = new Dictionary<string, Plan>
        {
            ["BasePower"] = new Plan { Strands = new[] { S(25f, 0.15f, 3.0f, 0.46f), S(118f, -0.22f, 2.6f, 0.36f) } },
            ["PowerObject_ArcaneCube"] = new Plan { Body = "Body", Strands = new[] { S(28f, 0.20f, 3.6f, 0.48f), S(118f, -0.30f, 3.2f, 0.38f) } },
            ["PowerObject_BeaconRobot"] = new Plan { Strands = new[] { S(12f, 0.20f, 2.9f, 0.44f), S(100f, 0.30f, 2.6f, 0.34f) } },
            ["PowerObject_Bell"] = new Plan { Strands = new[] { S(35f, 0.34f, 2.8f, 0.42f), S(140f, 0.30f, 2.5f, 0.34f) } },
            ["PowerObject_ChainPile"] = new Plan { Strands = new[] { S(20f, 0.25f, 3.1f, 0.44f), S(125f, -0.20f, 2.7f, 0.36f) } },
            ["PowerObject_Corruptor"] = new Plan { Body = "Creature{0}", Only = new[] { "Corruptor" }, Floats = true,
                Strands = new[] { S(8f, -0.30f, 1.55f, 0.26f), S(74f, 0.24f, 1.25f, 0.20f) } },
            ["PowerObject_CrystalBall"] = new Plan { Strands = new[] { S(35f, 0.18f, 3.1f, 0.44f), S(128f, -0.24f, 2.7f, 0.34f) } },
            ["PowerObject_CrystalSkull"] = new Plan { Body = "Body", Only = new[] { "CrystalSkull" },
                Strands = new[] { S(10f, -0.62f, 2.9f, 0.40f), S(80f, 0.52f, 2.6f, 0.32f) } },
            ["PowerObject_LeafHeart"] = new Plan { Strands = new[] { S(32f, 0.12f, 2.9f, 0.42f), S(112f, 0.30f, 2.4f, 0.32f) } },
            ["PowerObject_Phone"] = new Plan { Only = new[] { "Corps" }, Strands = new[] { S(0f, -0.62f, 2.8f, 0.40f), S(96f, 0.62f, 2.5f, 0.34f) } },
            ["PowerObject_PurpleHand"] = new Plan { Strands = new[] { S(12f, 0.10f, 2.7f, 0.42f), S(62f, -0.42f, 2.3f, 0.32f) } },
            ["PowerObject_Sniper"] = new Plan { Strands = new[] { S(65f, -0.35f, 1.9f, 0.36f), S(98f, 0.45f, 1.8f, 0.30f) } },
            ["PowerObject_TeddyBear"] = new Plan { Strands = new[] { S(20f, -0.34f, 2.9f, 0.44f), S(118f, 0.34f, 2.6f, 0.34f) } },
            ["PowerObject_Totem"] = new Plan { Strands = new[] { S(90f, 0.02f, 2.9f, 0.36f), S(35f, 0.12f, 2.4f, 0.28f) } },
            ["PowerObject_WoodenBoard"] = new Plan { Strands = new[] { S(30f, 0.30f, 2.6f, 0.44f), S(112f, -0.50f, 2.4f, 0.34f) } },
        };

        public static IEnumerable<string> Objects => Plans.Keys;

        [MenuItem("Tools/Props/Drape seaweed")]
        public static void DrapeAll()
        {
            Debug.Log("[Props] seaweed draped:\n" + Drape(new List<string>(Plans.Keys)));
            AssetDatabase.SaveAssets();
        }

        // One object's part and what falls on it: read from its prefab, simulated away from Unity, saved in its prefab.
        private sealed class Job
        {
            public string Name;
            public int Part;
            public List<Vector3> Triangles;
            public readonly List<Cloth> Cloths = new List<Cloth>();
        }

        /// <summary>
        /// Drapes these objects and saves their prefabs. Returns one line per object: its triangles, those of its seaweed,
        /// and how many of these go through it.
        /// </summary>
        public static string Drape(List<string> _names)
        {
            Directory.CreateDirectory(MeshesDir);
            var _jobs = new List<Job>();
            foreach (string _name in _names)
            {
                WithPrefab(_name, false, (_body, _part) =>
                    _jobs.Add(new Job { Name = _name, Part = _part, Triangles = TrianglesOf(_body, Plans[_name].Only) }));
            }
            System.Threading.Tasks.Parallel.ForEach(_jobs, Fall); // nothing of Unity's objects in there
            var _report = new StringBuilder();
            foreach (string _name in _names)
            {
                _report.Append(_name);
                WithPrefab(_name, true, (_body, _part) =>
                    _report.Append(Hang(_jobs.Find(_job => _job.Name == _name && _job.Part == _part), _body)));
                _report.Append('\n');
            }
            return _report.ToString();
        }

        private static void Fall(Job _job)
        {
            Plan _plan = Plans[_job.Name];
            var _solid = new Solid(_job.Triangles);
            for (int _k = 0; _k < _plan.Strands.Length; _k++)
            {
                var _cloth = new Cloth(_plan.Strands[(_k + _job.Part) % _plan.Strands.Length], _solid, _plan.Floats,
                    _k * 0.37f + _job.Part * 0.21f + _job.Name.Length * 0.13f);
                _cloth.Fall();
                _cloth.Settle();
                _solid.Add(_cloth.Triangles()); // the next one falls on this one too
                _job.Cloths.Add(_cloth);
            }
        }

        private static string Hang(Job _job, Transform _body)
        {
            Transform _old = _body.Find(ChildName);
            if (_old)
            {
                Object.DestroyImmediate(_old.gameObject);
            }
            string _file = _job.Name.Replace("PowerObject_", "") + (Plans[_job.Name].Body.Contains("{0}") ? _job.Part.ToString() : "");
            Mesh _mesh = SaveMesh($"{MeshesDir}/{ChildName}_{_file}.asset", _job.Cloths, _body);
            var _child = new GameObject(ChildName) { layer = _body.gameObject.layer };
            _child.transform.SetParent(_body, false);
            _child.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _child.AddComponent<MeshRenderer>().sharedMaterial = PropsAssetBuilder.ActMaterial(ChildName, "Corruption/Seaweed");
            _child.AddComponent<SeaweedStrands>();
            _child.SetActive(false);
            int _through = CountThrough(_mesh, _body, new Solid(_job.Triangles));
            return $" | {_job.Triangles.Count / 3} triangles, {_mesh.triangles.Length / 3} of seaweed, {_through} through";
        }

        // The power bar is a canvas lying on the table, a quarter turn about x, and each prefab keeps its own rotation under it.
        private static Quaternion OnTheTable(Quaternion _prefab) => Quaternion.Euler(90f, 0f, 0f) * _prefab;

        private static void WithPrefab(string _name, bool _save, System.Action<Transform, int> _do)
        {
            Plan _plan = Plans[_name];
            string _path = $"{PrefabsDir}/{_name}.prefab";
            GameObject _root = PrefabUtility.LoadPrefabContents(_path);
            try
            {
                Quaternion _saved = _root.transform.localRotation;
                Vector3 _place = _root.transform.localPosition;
                _root.transform.localPosition = Vector3.zero; // its foot on the floor of the simulation
                _root.transform.localRotation = OnTheTable(_saved);
                int _bodies = _plan.Body.Contains("{0}") ? 2 : 1;
                for (int _i = 0; _i < _bodies; _i++)
                {
                    _do(_plan.Body == "" ? _root.transform : _root.transform.Find(string.Format(_plan.Body, _i)), _i);
                }
                _root.transform.localRotation = _saved;
                _root.transform.localPosition = _place;
                if (_save)
                {
                    PrefabUtility.SaveAsPrefabAsset(_root, _path);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(_root);
            }
        }

        /// <summary>How many edges of the strands cross the object's own triangles (its prefab as saved): 0, or it shows.</summary>
        public static int CountThrough(GameObject _prefab)
        {
            string _name = _prefab.name;
            Plan _plan = Plans[_name];
            GameObject _root = Object.Instantiate(_prefab);
            try
            {
                _root.transform.localRotation = OnTheTable(_root.transform.localRotation);
                int _through = 0;
                foreach (SeaweedStrands _strands in _root.GetComponentsInChildren<SeaweedStrands>(true))
                {
                    Transform _body = _strands.transform.parent;
                    _through += CountThrough(_strands.GetComponent<MeshFilter>().sharedMesh, _body, new Solid(TrianglesOf(_body, _plan.Only)));
                }
                return _through;
            }
            finally
            {
                Object.DestroyImmediate(_root);
            }
        }

        private static int CountThrough(Mesh _mesh, Transform _body, Solid _solid)
        {
            Vector3[] _vertices = _mesh.vertices;
            for (int _i = 0; _i < _vertices.Length; _i++)
            {
                _vertices[_i] = _body.TransformPoint(_vertices[_i]);
            }
            int[] _triangles = _mesh.triangles;
            int _through = 0;
            for (int _i = 0; _i < _triangles.Length; _i += 3)
            {
                for (int _e = 0; _e < 3; _e++)
                {
                    if (_solid.Crosses(_vertices[_triangles[_i + _e]], _vertices[_triangles[_i + (_e + 1) % 3]]))
                    {
                        _through++;
                        break;
                    }
                }
            }
            return _through;
        }

        // ---- the object's triangles --------------------------------------------------------------------------------

        private static List<Vector3> TrianglesOf(Transform _body, string[] _only)
        {
            var _points = new List<Vector3>();
            foreach (Renderer _renderer in _body.GetComponentsInChildren<Renderer>(true))
            {
                if (_renderer.GetComponent<SeaweedStrands>() || (_only != null && System.Array.IndexOf(_only, _renderer.name) < 0))
                {
                    continue;
                }
                Mesh _mesh;
                bool _baked = false;
                if (_renderer is SkinnedMeshRenderer _skin)
                {
                    _mesh = new Mesh();
                    _skin.BakeMesh(_mesh, true);
                    _baked = true;
                }
                else
                {
                    MeshFilter _filter = _renderer.GetComponent<MeshFilter>();
                    if (!_filter || !_filter.sharedMesh || _renderer.GetComponent<TMPro.TMP_Text>())
                    {
                        continue;
                    }
                    _mesh = _filter.sharedMesh;
                }
                Vector3[] _vertices = _mesh.vertices;
                foreach (int _index in _mesh.triangles)
                {
                    _points.Add(_renderer.transform.TransformPoint(_vertices[_index]));
                }
                if (_baked)
                {
                    Object.DestroyImmediate(_mesh);
                }
            }
            return _points;
        }

        /// <summary>Triangles in a grid of cells: the nearest one to a point, and whether a segment crosses one.</summary>
        private sealed class Solid
        {
            private const float Cell = 0.12f;
            private const float Reach = 0.10f; // a point further than this from everything is free

            private readonly List<Vector3> _points = new List<Vector3>();
            private readonly Dictionary<Vector3Int, List<int>> _cells = new Dictionary<Vector3Int, List<int>>();

            public Bounds Bounds;
            public int Count => _points.Count / 3;

            public Solid(List<Vector3> _triangles)
            {
                Bounds = new Bounds(_triangles[0], Vector3.zero);
                foreach (Vector3 _point in _triangles)
                {
                    Bounds.Encapsulate(_point);
                }
                Add(_triangles);
            }

            public void Add(List<Vector3> _triangles)
            {
                for (int _i = 0; _i < _triangles.Count; _i += 3)
                {
                    int _id = _points.Count;
                    Vector3 _a = _triangles[_i], _b = _triangles[_i + 1], _c = _triangles[_i + 2];
                    _points.Add(_a);
                    _points.Add(_b);
                    _points.Add(_c);
                    Vector3Int _low = CellOf(Vector3.Min(_a, Vector3.Min(_b, _c)) - Vector3.one * Reach);
                    Vector3Int _high = CellOf(Vector3.Max(_a, Vector3.Max(_b, _c)) + Vector3.one * Reach);
                    for (int _x = _low.x; _x <= _high.x; _x++)
                    for (int _y = _low.y; _y <= _high.y; _y++)
                    for (int _z = _low.z; _z <= _high.z; _z++)
                    {
                        var _cell = new Vector3Int(_x, _y, _z);
                        if (!_cells.TryGetValue(_cell, out List<int> _list))
                        {
                            _cells[_cell] = _list = new List<int>();
                        }
                        _list.Add(_id);
                    }
                }
            }

            private static Vector3Int CellOf(Vector3 _p) =>
                new Vector3Int(Mathf.FloorToInt(_p.x / Cell), Mathf.FloorToInt(_p.y / Cell), Mathf.FloorToInt(_p.z / Cell));

            /// <summary>The nearest point of the object; false when nothing is within reach.</summary>
            public bool Nearest(Vector3 _p, out Vector3 _nearest, out float _distance)
            {
                _nearest = _p;
                _distance = Reach;
                if (!_cells.TryGetValue(CellOf(_p), out List<int> _list))
                {
                    return false;
                }
                float _best = Reach * Reach;
                bool _found = false;
                foreach (int _id in _list)
                {
                    Vector3 _q = OnTriangle(_p, _points[_id], _points[_id + 1], _points[_id + 2]);
                    float _d = (_q - _p).sqrMagnitude;
                    if (_d < _best)
                    {
                        _best = _d;
                        _nearest = _q;
                        _found = true;
                    }
                }
                _distance = Mathf.Sqrt(_best);
                return _found;
            }

            public bool Crosses(Vector3 _from, Vector3 _to)
            {
                if (!_cells.TryGetValue(CellOf((_from + _to) * 0.5f), out List<int> _list))
                {
                    return false;
                }
                Vector3 _d = _to - _from;
                foreach (int _id in _list)
                {
                    Vector3 _a = _points[_id], _e1 = _points[_id + 1] - _a, _e2 = _points[_id + 2] - _a;
                    Vector3 _h = Vector3.Cross(_d, _e2);
                    float _det = Vector3.Dot(_e1, _h);
                    if (Mathf.Abs(_det) < 1e-12f)
                    {
                        continue;
                    }
                    Vector3 _s = _from - _a;
                    float _u = Vector3.Dot(_s, _h) / _det;
                    Vector3 _q = Vector3.Cross(_s, _e1);
                    float _v = Vector3.Dot(_d, _q) / _det, _t = Vector3.Dot(_e2, _q) / _det;
                    if (_u >= 0f && _v >= 0f && _u + _v <= 1f && _t >= 0f && _t <= 1f)
                    {
                        return true;
                    }
                }
                return false;
            }

            // Closest point of a triangle (Ericson, Real-Time Collision Detection, 5.1.5).
            private static Vector3 OnTriangle(Vector3 _p, Vector3 _a, Vector3 _b, Vector3 _c)
            {
                Vector3 _ab = _b - _a, _ac = _c - _a, _ap = _p - _a;
                float _d1 = Vector3.Dot(_ab, _ap), _d2 = Vector3.Dot(_ac, _ap);
                if (_d1 <= 0f && _d2 <= 0f) return _a;
                Vector3 _bp = _p - _b;
                float _d3 = Vector3.Dot(_ab, _bp), _d4 = Vector3.Dot(_ac, _bp);
                if (_d3 >= 0f && _d4 <= _d3) return _b;
                float _vc = _d1 * _d4 - _d3 * _d2;
                if (_vc <= 0f && _d1 >= 0f && _d3 <= 0f) return _a + _ab * (_d1 / (_d1 - _d3));
                Vector3 _cp = _p - _c;
                float _d5 = Vector3.Dot(_ab, _cp), _d6 = Vector3.Dot(_ac, _cp);
                if (_d6 >= 0f && _d5 <= _d6) return _c;
                float _vb = _d5 * _d2 - _d1 * _d6;
                if (_vb <= 0f && _d2 >= 0f && _d6 <= 0f) return _a + _ac * (_d2 / (_d2 - _d6));
                float _va = _d3 * _d6 - _d5 * _d4;
                if (_va <= 0f && _d4 - _d3 >= 0f && _d5 - _d6 >= 0f) return _b + (_c - _b) * ((_d4 - _d3) / (_d4 - _d3 + _d5 - _d6));
                float _sum = 1f / (_va + _vb + _vc);
                return _a + _ab * (_vb * _sum) + _ac * (_vc * _sum);
            }
        }

        // ---- a strand ----------------------------------------------------------------------------------------------

        private sealed class Cloth
        {
            private readonly Solid _solid;
            private readonly bool _floats;
            private readonly int _rows;
            private readonly float _width, _length;
            private readonly Vector3[] _now, _before;
            private Vector3[,] _fine; // [row, column] of the saved mesh
            private float[,] _free;

            public readonly float Seed;
            public int FineRows => _fine.GetLength(0);
            public int FineColumns => _fine.GetLength(1);
            public float Length => _length;
            public float HalfWidth => _width * 0.5f;
            public Vector3 At(int _r, int _c) => _fine[_r, _c];
            public float Free(int _r, int _c) => _free[_r, _c];

            public Cloth(Strand _strand, Solid _solid, bool _floats, float _seed)
            {
                this._solid = _solid;
                this._floats = _floats;
                Seed = _seed;
                _width = _strand.Width;
                _length = _strand.Length;
                _rows = Mathf.CeilToInt(_length / Spacing) + 1;
                _now = new Vector3[_rows * Columns];
                Quaternion _turn = Quaternion.Euler(0f, -_strand.Angle, 0f);
                Vector3 _along = _turn * Vector3.right, _across = _turn * Vector3.forward;
                Vector3 _middle = new Vector3(_solid.Bounds.center.x, _solid.Bounds.max.y + 0.12f, _solid.Bounds.center.z)
                                  + _across * _strand.Across + _along * _strand.Along;
                for (int _r = 0; _r < _rows; _r++)
                {
                    // Not laid straight: a slow wave, so no two strands look ruled.
                    float _x = (_r / (_rows - 1f) - 0.5f) * _length;
                    float _bend = 0.10f * Mathf.Sin(_x * 2.6f + _seed * 9f) + 0.05f * Mathf.Sin(_x * 5.3f + _seed * 23f);
                    for (int _c = 0; _c < Columns; _c++)
                    {
                        float _y = (_c / (Columns - 1f) - 0.5f) * _width;
                        _now[_r * Columns + _c] = _middle + _along * _x + _across * (_y + _bend) + Vector3.up * (0.03f * Mathf.Abs(_x));
                    }
                }
                _before = (Vector3[])_now.Clone();
            }

            public void Fall()
            {
                float _rowGap = _length / (_rows - 1f), _columnGap = _width / (Columns - 1f), _diagonal = Mathf.Sqrt(_rowGap * _rowGap + _columnGap * _columnGap);
                for (int _step = 0; _step < Steps; _step++)
                {
                    float _calm = Mathf.Lerp(0.94f, 0.80f, _step / (float)Steps);
                    for (int _i = 0; _i < _now.Length; _i++)
                    {
                        Vector3 _move = Vector3.ClampMagnitude((_now[_i] - _before[_i]) * _calm + Vector3.down * 0.0022f, LongestMove);
                        _before[_i] = _now[_i];
                        _now[_i] += _move;
                    }
                    for (int _pass = 0; _pass < Passes; _pass++)
                    {
                        for (int _r = 0; _r < _rows; _r++)
                        {
                            for (int _c = 0; _c < Columns; _c++)
                            {
                                int _i = _r * Columns + _c;
                                if (_r + 1 < _rows) Pull(_i, _i + Columns, _rowGap, 1f);
                                if (_c + 1 < Columns) Pull(_i, _i + 1, _columnGap, 1f);
                                if (_r + 1 < _rows && _c + 1 < Columns)
                                {
                                    Pull(_i, _i + Columns + 1, _diagonal, 0.5f);
                                    Pull(_i + 1, _i + Columns, _diagonal, 0.5f);
                                }
                                if (_r + 2 < _rows) Pull(_i, _i + 2 * Columns, 2f * _rowGap, 0.06f);       // hardly stiff along it
                                if (_c + 2 < Columns) Pull(_i, _i + 2, 2f * _columnGap, 0.12f);
                            }
                        }
                        if (_pass % 2 == 0) // the pulls of two passes stay under the thickness
                        {
                            for (int _i = 0; _i < _now.Length; _i++)
                            {
                                Collide(_i);
                            }
                        }
                    }
                }
            }

            private void Pull(int _a, int _b, float _gap, float _strength)
            {
                Vector3 _d = _now[_b] - _now[_a];
                float _now2 = _d.magnitude;
                if (_now2 < 1e-6f)
                {
                    return;
                }
                Vector3 _fix = Vector3.ClampMagnitude(_d * (0.5f * _strength * (_now2 - _gap) / _now2), LongestMove);
                _now[_a] += _fix;
                _now[_b] -= _fix;
            }

            private void Collide(int _i)
            {
                Vector3 _p = _now[_i];
                if (_solid.Nearest(_p, out Vector3 _on, out float _distance) && _distance < Thickness)
                {
                    Vector3 _away = _distance > 1e-5f ? (_p - _on) / _distance : Vector3.up;
                    _p = _on + _away * Thickness;
                    // it is slimy, but it grips: most of its slide along the object is taken back
                    Vector3 _slide = _p - _before[_i];
                    _slide -= _away * Vector3.Dot(_slide, _away);
                    _p -= _slide * 0.55f;
                }
                if (!_floats && _p.y < Floor + Thickness * 0.5f)
                {
                    _p.y = Floor + Thickness * 0.5f;
                    _p.x = Mathf.Lerp(_p.x, _before[_i].x, 0.5f);
                    _p.z = Mathf.Lerp(_p.z, _before[_i].z, 0.5f);
                }
                _now[_i] = _p;
            }

            /// <summary>The fine mesh: smooth between the cloth's points, kept off the object, and how free each point is.</summary>
            public void Settle()
            {
                int _fineRows = (_rows - 1) * Refine + 1, _fineColumns = (Columns - 1) * 2 + 1;
                _fine = new Vector3[_fineRows, _fineColumns];
                for (int _r = 0; _r < _fineRows; _r++)
                {
                    for (int _c = 0; _c < _fineColumns; _c++)
                    {
                        _fine[_r, _c] = Smooth(_r / (float)Refine, _c / 2f);
                    }
                }
                for (int _turn = 0; _turn < 6; _turn++)
                {
                    for (int _r = 0; _r < _fineRows; _r++)
                    for (int _c = 0; _c < _fineColumns; _c++)
                    {
                        PushOut(ref _fine[_r, _c]);
                    }
                    if (_turn < 4)
                    {
                        Soften();
                    }
                }
                // Lifted off one thorn it may meet another part: the best state seen is kept.
                var _best = (Vector3[,])_fine.Clone();
                int _fewest = int.MaxValue;
                for (int _turn = 0; _turn < 24 && _fewest > 0; _turn++)
                {
                    var _asItWas = (Vector3[,])_fine.Clone();
                    int _thorns = LiftOffThorns();
                    if (_thorns < _fewest)
                    {
                        _fewest = _thorns;
                        _best = _asItWas;
                    }
                }
                _fine = _best;
                Measure();
            }

            // A thorn finer than the mesh (the heart's leaves) can still pass between two of its points: they rise over it.
            // Returns how many there were.
            private int LiftOffThorns()
            {
                int _count = 0;
                for (int _r = 0; _r < FineRows - 1; _r++)
                for (int _c = 0; _c < FineColumns - 1; _c++)
                {
                    Vector3 _a = _fine[_r, _c], _b = _fine[_r + 1, _c], _e = _fine[_r + 1, _c + 1], _f = _fine[_r, _c + 1];
                    if (!_solid.Crosses(_a, _b) && !_solid.Crosses(_b, _e) && !_solid.Crosses(_a, _e) && !_solid.Crosses(_e, _f) && !_solid.Crosses(_f, _a))
                    {
                        continue;
                    }
                    _count++;
                    Vector3 _up = Vector3.Cross(_e - _b, _b - _a).normalized * 0.012f;
                    for (int _k = Mathf.Max(0, _r - 1); _k <= Mathf.Min(FineRows - 1, _r + 2); _k++)
                    {
                        _fine[_k, _c] += _up;
                        _fine[_k, _c + 1] += _up;
                    }
                }
                return _count;
            }

            private void PushOut(ref Vector3 _p)
            {
                if (_solid.Nearest(_p, out Vector3 _on, out float _distance) && _distance < SavedGap)
                {
                    _p = _on + (_distance > 1e-5f ? (_p - _on) / _distance : Vector3.up) * SavedGap;
                }
                if (!_floats)
                {
                    _p.y = Mathf.Max(_p.y, Floor);
                }
            }

            private void Soften()
            {
                var _copy = (Vector3[,])_fine.Clone();
                for (int _r = 1; _r < FineRows - 1; _r++)
                for (int _c = 0; _c < FineColumns; _c++)
                {
                    _fine[_r, _c] = Vector3.Lerp(_copy[_r, _c], (_copy[_r - 1, _c] + _copy[_r + 1, _c]) * 0.5f, 0.4f);
                }
            }

            private Vector3 Smooth(float _r, float _c)
            {
                int _r1 = Mathf.Min((int)_r, _rows - 2), _c1 = Mathf.Min((int)_c, Columns - 2);
                float _tr = _r - _r1, _tc = _c - _c1;
                var _line = new Vector3[4];
                for (int _k = -1; _k <= 2; _k++)
                {
                    int _column = Mathf.Clamp(_c1 + _k, 0, Columns - 1);
                    _line[_k + 1] = Spline(P(_r1 - 1, _column), P(_r1, _column), P(_r1 + 1, _column), P(_r1 + 2, _column), _tr);
                }
                return Spline(_line[0], _line[1], _line[2], _line[3], _tc);
            }

            private Vector3 P(int _r, int _c) => _now[Mathf.Clamp(_r, 0, _rows - 1) * Columns + _c];

            private static Vector3 Spline(Vector3 _a, Vector3 _b, Vector3 _c, Vector3 _d, float _t) =>
                0.5f * (2f * _b + (_c - _a) * _t + (2f * _a - 5f * _b + 4f * _c - _d) * (_t * _t) + (3f * _b - _a - 3f * _c + _d) * (_t * _t * _t));

            // How far a point is from what it could enter tells how much it may move: stuck, or free to sway. One value per
            // row, the least free of the row and its neighbours, so a strand never sways where one of its edges touches.
            private void Measure()
            {
                var _row = new float[FineRows];
                for (int _r = 0; _r < FineRows; _r++)
                {
                    float _least = 1f;
                    for (int _c = 0; _c < FineColumns; _c++)
                    {
                        _least = Mathf.Min(_least, Clearance(_fine[_r, _c]));
                    }
                    _row[_r] = _least;
                }
                _free = new float[FineRows, FineColumns];
                for (int _r = 0; _r < FineRows; _r++)
                {
                    float _least = 1f, _sum = 0f;
                    for (int _k = -4; _k <= 4; _k++)
                    {
                        float _there = _row[Mathf.Clamp(_r + _k, 0, FineRows - 1)];
                        _least = Mathf.Min(_least, _there);
                        _sum += _there;
                    }
                    for (int _c = 0; _c < FineColumns; _c++)
                    {
                        _free[_r, _c] = Mathf.Min(_sum / 9f, _least + 0.25f);
                    }
                }
            }

            // 0 when it touches, 1 from a quarter of a unit away.
            private float Clearance(Vector3 _p)
            {
                float _near = 0.25f;
                for (float _reach = 0f; _reach <= 0.18f; _reach += 0.06f) // Nearest sees 0.1 around a point: probe around it
                {
                    foreach (Vector3 _way in Ways)
                    {
                        if (_solid.Nearest(_p + _way * _reach, out Vector3 _on, out _))
                        {
                            _near = Mathf.Min(_near, Vector3.Distance(_p, _on));
                        }
                        if (_reach == 0f) break;
                    }
                }
                if (!_floats)
                {
                    _near = Mathf.Min(_near, _p.y - Floor + 0.02f);
                }
                return Mathf.Clamp01((_near - 0.045f) / 0.20f);
            }

            private static readonly Vector3[] Ways = { Vector3.left, Vector3.right, Vector3.forward, Vector3.back, Vector3.up, Vector3.down };

            public List<Vector3> Triangles()
            {
                var _points = new List<Vector3>();
                for (int _r = 0; _r < FineRows - 1; _r++)
                for (int _c = 0; _c < FineColumns - 1; _c++)
                {
                    _points.Add(_fine[_r, _c]);
                    _points.Add(_fine[_r + 1, _c]);
                    _points.Add(_fine[_r + 1, _c + 1]);
                    _points.Add(_fine[_r, _c]);
                    _points.Add(_fine[_r + 1, _c + 1]);
                    _points.Add(_fine[_r, _c + 1]);
                }
                return _points;
            }
        }

        // ---- the mesh ----------------------------------------------------------------------------------------------

        private static Mesh SaveMesh(string _path, List<Cloth> _cloths, Transform _body)
        {
            var _vertices = new List<Vector3>();
            var _normals = new List<Vector3>();
            var _tangents = new List<Vector4>();
            var _uv = new List<Vector2>();
            var _strand = new List<Vector4>();
            var _triangles = new List<int>();
            foreach (Cloth _cloth in _cloths)
            {
                int _first = _vertices.Count, _rows = _cloth.FineRows, _columns = _cloth.FineColumns;
                for (int _r = 0; _r < _rows; _r++)
                for (int _c = 0; _c < _columns; _c++)
                {
                    Vector3 _along = _cloth.At(Mathf.Min(_r + 1, _rows - 1), _c) - _cloth.At(Mathf.Max(_r - 1, 0), _c);
                    Vector3 _across = _cloth.At(_r, Mathf.Min(_c + 1, _columns - 1)) - _cloth.At(_r, Mathf.Max(_c - 1, 0));
                    // The side that faced the sky when it fell is the outer side.
                    Vector3 _normal = Vector3.Cross(_across, _along).normalized;
                    _vertices.Add(_body.InverseTransformPoint(_cloth.At(_r, _c)));
                    _normals.Add(_body.InverseTransformDirection(_normal));
                    Vector3 _t = _body.InverseTransformDirection(_along.normalized);
                    _tangents.Add(new Vector4(_t.x, _t.y, _t.z, 1f));
                    float _v = _r / (_rows - 1f);
                    _uv.Add(new Vector2(_c / (_columns - 1f), _v));
                    _strand.Add(new Vector4(_cloth.Free(_r, _c), _v * _cloth.Length, Mathf.Repeat(_cloth.Seed, 1f), _cloth.HalfWidth));
                    if (_r + 1 < _rows && _c + 1 < _columns)
                    {
                        int _i = _first + _r * _columns + _c;
                        _triangles.AddRange(new[] { _i, _i + _columns + 1, _i + _columns, _i, _i + 1, _i + _columns + 1 });
                    }
                }
            }
            var _mesh = AssetDatabase.LoadAssetAtPath<Mesh>(_path);
            bool _new = !_mesh;
            if (_new)
            {
                _mesh = new Mesh();
            }
            _mesh.Clear();
            _mesh.name = Path.GetFileNameWithoutExtension(_path);
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetTangents(_tangents);
            _mesh.SetUVs(0, _uv);
            _mesh.SetUVs(1, _strand);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
            Bounds _bounds = _mesh.bounds;
            _bounds.Expand(0.3f); // the shader moves it
            _mesh.bounds = _bounds;
            if (_new)
            {
                AssetDatabase.CreateAsset(_mesh, _path);
            }
            EditorUtility.SetDirty(_mesh);
            return _mesh;
        }
    }
}
