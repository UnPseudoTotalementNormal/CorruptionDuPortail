using CorruptionDuPortail.Domain;
using NUnit.Framework;
using Presentation;
using UnityEngine;

namespace Tests.Editor
{
    public class DaySkipTableTests
    {
        [Test]
        public void TableHeight_VotedRender()
        {
            Assert.AreEqual(3.6f, DaySkipTableLayout.TableHeight(11.3f, 37.1f), 0.001f);
        }

        [Test]
        public void TableHeight_StaysAtTheSamePlaceOnScreen()
        {
            // A closer circle lifts the table, a deeper floor lengthens its legs: same angle under the eye both ways.
            float _voted = (11.3f - DaySkipTableLayout.TableHeight(11.3f, 37.1f)) / 37.1f;
            Assert.AreEqual(_voted, (11.3f - DaySkipTableLayout.TableHeight(11.3f, 20f)) / 20f, 0.001f);
            Assert.AreEqual(_voted, (21.3f - DaySkipTableLayout.TableHeight(21.3f, 37.1f)) / 37.1f, 0.001f);
        }

        [Test]
        public void TableHeight_NeverUnderTheTurnedShape()
        {
            Assert.AreEqual(DaySkipTableLayout.MinTableHeight, DaySkipTableLayout.TableHeight(1f, 37.1f));
        }

        [Test]
        public void RecapText_JustAboveTheEye()
        {
            Assert.AreEqual(12.06f, DaySkipTableLayout.RecapTextHeight(11.3f, 37.1f), 0.001f);
        }

        [TestCase(3.6f)]
        [TestCase(13.6f)]
        public void TableMesh_ReachesItsHeight(float _height)
        {
            Mesh _mesh = DaySkipTable.TableMesh(_height);
            Assert.AreEqual(_height, _mesh.bounds.max.y, 0.001f);
            Assert.AreEqual(0f, _mesh.bounds.min.y, 0.001f);
            Assert.AreEqual(2, _mesh.subMeshCount);
            Object.DestroyImmediate(_mesh);
        }

        [Test]
        public void ButtonMesh_CarvingOverThePuck()
        {
            Mesh _mesh = DaySkipTable.ButtonMesh();
            Assert.AreEqual(3, _mesh.subMeshCount);
            Assert.AreEqual(0.83f, _mesh.bounds.max.y, 0.001f);
            Object.DestroyImmediate(_mesh);
        }

        // Vrac 09/12: the turned sides were wound inwards, so the back-culled column of the message stand read black.
        [Test]
        public void TurnedMeshes_FaceOutwards()
        {
            foreach (Mesh _mesh in new[] { DaySkipTable.TableMesh(3.6f), DaySkipTable.ButtonMesh(), MessageStationStand.StandMesh(12f, 2.8f) })
            {
                Vector3[] _v = _mesh.vertices;
                Vector3[] _n = _mesh.normals;
                for (int _s = 0; _s < _mesh.subMeshCount; _s++)
                {
                    int[] _t = _mesh.GetTriangles(_s);
                    for (int _i = 0; _i < _t.Length; _i += 3)
                    {
                        Vector3 _face = Vector3.Cross(_v[_t[_i + 1]] - _v[_t[_i]], _v[_t[_i + 2]] - _v[_t[_i]]);
                        if (_face.sqrMagnitude < 1e-10f) continue;
                        Assert.Greater(Vector3.Dot(_face, _n[_t[_i]]), 0f, $"{_mesh.name} submesh {_s} triangle {_i / 3}");
                    }
                }
                Object.DestroyImmediate(_mesh);
            }
        }

        [TestCase(12.7f)]
        [TestCase(17.4f)]
        public void StandMesh_StandsOnTheFloorUpToItsTop(float _height)
        {
            Mesh _mesh = MessageStationStand.StandMesh(_height, 2.8f);
            Assert.AreEqual(0f, _mesh.bounds.min.y, 0.001f);
            Assert.AreEqual(_height, _mesh.bounds.max.y, 0.001f);
            Assert.AreEqual(2.8f, _mesh.bounds.extents.x, 0.01f);
            Object.DestroyImmediate(_mesh);
        }

        [Test]
        public void StandMesh_NeverUnderTheTurnedShape()
        {
            Mesh _mesh = MessageStationStand.StandMesh(1f, 2.8f);
            Assert.AreEqual(MessageStationStand.MinHeight, _mesh.bounds.max.y, 0.001f);
            Object.DestroyImmediate(_mesh);
        }
    }
}
