using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GuitarAR.Modes.FretOverlay;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GuitarAR.Tests
{
    /// <summary>Goes through the whole setup as a player would, using the real prefab, with made-up hands and sightings.</summary>
    public class FretOverlayFlowTests
    {
        sealed class FakeCamera : IStickerSource
        {
            public StickerCameraState State { get; set; } = StickerCameraState.Off;
            public event Action<double, CameraView, NativeArray<StickerSighting>> Searched;
            public Action<double, CameraView, List<RectInt>> WhereToLook { get; set; }
            public double Now { get; set; }
            public void Begin() => State = StickerCameraState.Running;
            public void End() => State = StickerCameraState.Off;
            public void Send(CameraView view, StickerSighting[] seen)
            {
                if (State != StickerCameraState.Running) return;
                using var array = new NativeArray<StickerSighting>(seen, Allocator.Temp);
                Searched?.Invoke(Now, view, array);
            }
        }

        const float Dt = 1f / 60f;
        static readonly (int id, Pose onNeck)[] Stickers =
        {
            (1, new Pose(new Vector3(0.03f, 0f, -0.09f), Quaternion.LookRotation(new Vector3(-0.8f, 0.4f, -0.1f), Vector3.forward))),
            (3, new Pose(new Vector3(0.07f, -0.02f, 0.40f), Quaternion.LookRotation(new Vector3(-0.9f, 0.2f, 0.1f), Vector3.forward)))
        };

        readonly List<GameObject> _objects = new List<GameObject>();
        string _path;
        FakeCamera _camera;
        FretOverlayMode _mode;
        PracticeContext _context;
        Pose _guitar;
        double _time;
        Unity.Mathematics.Random _random;

        [SetUp]
        public void SetUp()
        {
            _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            _guitar = new Pose(new Vector3(-0.42f, 1.16f, 0.28f), Quaternion.LookRotation(new Vector3(1f, -0.25f, 0.05f), new Vector3(0.05f, 0.15f, 1f)));
            _random = new Unity.Mathematics.Random(3);
            _time = 100;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject o in _objects) Object.DestroyImmediate(o);
            _objects.Clear();
            File.Delete(_path);
        }

        T Make<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _objects.Add(go);
            return go.AddComponent<T>();
        }

        void Open()
        {
            Transform head = Make<Light>("head").transform;
            head.position = new Vector3(-0.1f, 1.52f, 0.04f);
            _context = new PracticeContext(Make<HandTracker>("hands"), Make<ModeHost>("modes"), head, null);
            var prefab = Resources.Load<FretOverlayMode>("GuitarARModes/FretOverlay");
            Assert.IsNotNull(prefab, "the menu finds the mode by this path");
            _mode = Object.Instantiate(prefab);
            _objects.Add(_mode.gameObject);
            _mode.StickerSource = _camera = new FakeCamera();
            _mode.SetupPath = _path;
            Call("Enter", _context);
        }

        void Call(string method, params object[] arguments) =>
            typeof(PracticeMode).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_mode, arguments);

        void Frame()
        {
            _time += Dt;
            _camera.Now = _time;
            var eye = new Vector3(-0.1f + 0.12f * Mathf.Sin((float)_time * 2f), 1.52f + 0.04f * Mathf.Sin((float)_time * 3f), 0.04f);
            Vector3 target = _guitar.position + _guitar.rotation * new Vector3(0f, 0f, 0.18f);
            CameraView view = SimulatedCamera.View(new Rigid(new Pose(eye, Quaternion.LookRotation(target - eye, Vector3.forward))));
            var seen = new List<StickerSighting>();
            foreach (var (id, onNeck) in Stickers)
            {
                var s = new StickerSighting { Id = id };
                for (int i = 0; i < 4; i++)
                {
                    view.TryProject((new Rigid(_guitar) * new Rigid(onNeck)).Apply(StickerLayout.Corner(i)), out double2 p);
                    s[i] = p + _random.NextDouble2(-0.15, 0.15);
                }
                seen.Add(s);
            }
            _camera.Send(view, seen.ToArray());
            _mode.Tick(Dt);
        }

        void PointAt(Vector3 onNeck)
        {
            HandFrame hand = _context.Hands.Get(_context.Neck.Shape.LeftHanded ? Side.Left : Side.Right);
            hand.IsTracked = true;
            int tip = (int)HandJoint.IndexTip;
            for (int i = 0; i < 70; i++)
            {
                Vector3 target = _guitar.position + _guitar.rotation * onNeck;
                float away = Mathf.Max(0f, 1f - i / 12f) * 0.2f;
                hand.Joints[tip] = new Pose(target + Vector3.back * away, Quaternion.identity);
                FretOverlayMode.Step before = _mode.Now;
                Frame();
                if (_mode.Now != before) return;
            }
        }

        float ErrorAtFret(int fret)
        {
            GuitarNeckShape shape = _context.Neck.Shape;
            return Vector3.Distance(_context.Neck.NoteWorldPosition(1, fret), _guitar.position + _guitar.rotation * shape.NotePosition(1, fret));
        }

        Vector3 Fret12 => new Vector3(0f, 0f, GuitarNeckShape.Standard.FretDistance(12));

        [Test]
        public void WithStickersTheNeckIsFollowedAndRememberedNextTime()
        {
            Open();
            Assert.AreEqual(FretOverlayMode.Step.Choose, _mode.Now);
            _mode.Press("With stickers");
            for (int i = 0; i < 200 && _mode.Now == FretOverlayMode.Step.LookAtStickers; i++) Frame();
            Assert.AreEqual(FretOverlayMode.Step.TouchNut, _mode.Now, _mode.PanelText);

            // The guitar shifts between touches, which must not matter.
            PointAt(Vector3.zero);
            _guitar.position += new Vector3(0.02f, -0.01f, 0.01f);
            for (int i = 0; i < 30; i++) Frame();
            PointAt(Fret12);
            _guitar.position += new Vector3(-0.01f, 0.02f, 0f);
            for (int i = 0; i < 30; i++) Frame();
            PointAt(new Vector3(-0.12f, 0f, 0.55f));
            Assert.AreEqual(FretOverlayMode.Step.Align, _mode.Now, _mode.PanelText);
            for (int i = 0; i < 20; i++) Frame();
            Assert.Less(ErrorAtFret(1), 0.003f);
            Assert.Less(ErrorAtFret(12), 0.003f);

            Vector3 before = Quaternion.Inverse(_guitar.rotation) * (_context.Neck.Pose.position - _guitar.position);
            _mode.Press("Up");
            Frame();
            Vector3 after = Quaternion.Inverse(_guitar.rotation) * (_context.Neck.Pose.position - _guitar.position);
            Assert.AreEqual(0.002f, after.x - before.x, 0.0007f);
            _mode.Press("Down");
            _mode.Press("Looks right");
            Assert.AreEqual(FretOverlayMode.Step.Play, _mode.Now);

            _guitar = new Pose(_guitar.position + new Vector3(0.05f, 0.04f, -0.03f), Quaternion.Euler(6f, -5f, 4f) * _guitar.rotation);
            for (int i = 0; i < 90; i++) Frame();
            Assert.Less(ErrorAtFret(5), 0.003f, "after the guitar moved");

            Call("Exit");
            Assert.IsFalse(_context.Neck.IsLocated);

            Open();
            Assert.AreEqual(FretOverlayMode.Step.Play, _mode.Now, "a saved guitar needs no setup");
            for (int i = 0; i < 60; i++) Frame();
            Assert.IsTrue(_context.Neck.IsLocated);
            Assert.Less(ErrorAtFret(5), 0.003f, "after loading");
            Call("Exit");
        }

        [Test]
        public void WithoutStickersThreeTouchesAreEnough([Values(false, true)] bool leftHanded)
        {
            Open();
            if (leftHanded) _mode.Press("Guitar: right-handed");
            _mode.Press("Without stickers");
            PointAt(Vector3.zero);
            PointAt(new Vector3(0f, 0f, 0.12f));
            Assert.AreEqual(FretOverlayMode.Step.TouchFret12, _mode.Now);
            StringAssert.Contains("can't be fret 12", _mode.PanelText);
            PointAt(Fret12);
            PointAt(new Vector3(leftHanded ? 0.12f : -0.12f, 0f, 0.55f));
            Assert.AreEqual(FretOverlayMode.Step.Align, _mode.Now, _mode.PanelText);
            Assert.Less(ErrorAtFret(1), 0.002f);
            Assert.Less(ErrorAtFret(12), 0.002f);
            _mode.Press("Looks right");

            _guitar.position += new Vector3(0.03f, 0.05f, 0f);
            _mode.Press("Realign");
            PointAt(Vector3.zero);
            PointAt(Fret12);
            Assert.AreEqual(FretOverlayMode.Step.Align, _mode.Now, "two touches are enough to realign");
            Assert.Less(ErrorAtFret(5), 0.002f);
            Call("Exit");
        }

        [Test]
        public void OtherModesCanChooseTheNotes()
        {
            Open();
            _mode.Press("Without stickers");
            PointAt(Vector3.zero);
            PointAt(Fret12);
            PointAt(new Vector3(-0.12f, 0f, 0.55f));
            _mode.Press("Looks right");
            Frame();
            StringAssert.Contains("E minor", _mode.PanelText);
            Mesh Marks() => _mode.GetComponentInChildren<FretboardView>().GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(6 * 4, Marks().vertexCount);

            _context.Neck.ShowNotes(new[] { new FretNote(2, 1, Finger.Index) });
            Frame();
            Assert.AreEqual(4, Marks().vertexCount);
            Vector3 drawn = Marks().vertices[0];
            Assert.Less(Vector3.Distance(drawn, _context.Neck.Shape.NotePosition(2, 1)), 0.004f);

            _context.Neck.ShowNotes(null);
            Assert.AreEqual(6 * 4, Marks().vertexCount);
            Call("Exit");
        }

        [Test]
        public void TheDrawnGuitarOnlyAppearsInTheDemo()
        {
            Open();
            bool Drawn() => _mode.transform.Find("Marks on the neck/Virtual guitar") != null;
            _mode.Press("Without stickers");
            PointAt(Vector3.zero);
            PointAt(Fret12);
            PointAt(new Vector3(-0.12f, 0f, 0.55f));
            _mode.Press("Looks right");
            Assert.IsFalse(Drawn(), "it would cover the real guitar");
            _mode.Press("Set up again");
            _mode.UseDemoNeck();
            Assert.IsTrue(Drawn());
            _mode.Press("Set up again");
            Assert.IsFalse(Drawn());
            Call("Exit");
        }

        [Test]
        public void TheStyleSetsTheNeckAndIsRemembered()
        {
            Open();
            Assert.AreEqual(20, _context.Neck.Shape.FretCount, "acoustic is the default");
            _mode.Press("Guitar: right-handed");
            _mode.Press("Style: Acoustic");
            Assert.AreEqual(0.043f, _context.Neck.Shape.StringSpreadAtNut, 1e-6f, "classical necks are wide");
            Assert.IsTrue(_context.Neck.Shape.LeftHanded);
            _mode.UseDemoNeck();
            _mode.Press("Style: Classical");
            Assert.AreEqual(1, _mode.GetComponentsInChildren<MeshFilter>().Count(m => m.name == "Virtual guitar"));
            Assert.AreEqual(FretOverlayMode.Step.Play, _mode.Now);
            Call("Exit");

            Open();
            Assert.AreEqual(22, _context.Neck.Shape.FretCount);
            Assert.AreEqual(0.035f, _context.Neck.Shape.StringSpreadAtNut, 1e-6f);
            Assert.IsTrue(_context.Neck.Shape.LeftHanded);
            _mode.Press("Style: Electric, double cut");
            _mode.Press("Style: Electric, single cut");
            _mode.Press("Style: Acoustic");
            Call("Exit");
        }

        [Test]
        public void TheDrawnGuitarFitsTheNeck([Values] GuitarKind kind, [Values(false, true)] bool leftHanded, [Values(0.577f, 0.648f)] float scaleLength)
        {
            GuitarNeckShape shape = GuitarStyle.Get((int)kind).Neck(leftHanded);
            shape.ScaleLength = scaleLength;
            GameObject guitar = VirtualGuitar.Create(kind, shape, Make<Light>("parent").transform);
            Mesh mesh = guitar.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] at = mesh.vertices, facing = mesh.normals;
            Assert.IsNotNull(guitar.GetComponent<MeshRenderer>().sharedMaterial);
            for (int i = 0; i < at.Length; i++)
            {
                Assert.IsTrue(math.all(math.isfinite(at[i])), "vertex " + i);
                Assert.AreEqual(1f, facing[i].magnitude, 0.001f, "normal " + i);
            }
            // Wound strings and plain ones must lie on the sides where their notes are drawn.
            Vector2[] surface = mesh.uv;
            float wound = Enumerable.Range(0, at.Length).Where(i => surface[i].x == 5f && Mathf.Abs(at[i].z) < 0.001f).Average(i => at[i].x);
            Assert.Greater(wound * shape.NotePosition(6, 0).x, 0f);
            Assert.That(mesh.bounds.max.z / scaleLength, Is.InRange(1.2f, 1.4f), "the body carries on past the bridge");
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void EveryChordIsPlayable()
        {
            foreach (ChordShape chord in ChordShape.Beginner)
            {
                Assert.AreEqual(6, chord.Notes.Select(n => n.String).Distinct().Count(), chord.Name);
                foreach (FretNote note in chord.Notes)
                    Assert.AreEqual(!note.Muted && note.Fret > 0, note.Finger.HasValue, $"{chord.Name}, string {note.String}");
            }
        }
    }
}
