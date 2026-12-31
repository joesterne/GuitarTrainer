using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace GuitarAR.Modes.Chords.Tests
{
    public class ChordTests
    {
        static IEnumerable<Chord> AllChords() =>
            from root in Enumerable.Range(0, 12) from ChordType type in Enum.GetValues(typeof(ChordType)) select new Chord(root, type);

        static string Describe(Chord chord, ChordVoicing v) => chord.Name + " " + string.Join(" ", v.Notes.Reverse().Select(n => n.Muted ? "x" : n.Fret + (n.Finger == null ? "" : "/" + (int)n.Finger)));

        [Test]
        public void EveryShapeSoundsItsChord()
        {
            foreach (Chord chord in AllChords())
            {
                Assert.IsNotEmpty(ChordShapes.For(chord), chord.Name);
                foreach (ChordVoicing v in ChordShapes.For(chord))
                {
                    int[] heard = v.Notes.Where(n => !n.Muted).Select(ChordVoicing.PitchOf).ToArray();
                    int lowest = heard.Last();
                    heard = heard.Distinct().ToArray();
                    CollectionAssert.IsSubsetOf(heard, chord.Pitches, Describe(chord, v));
                    // Guitarists often leave the fifth out of a seventh chord. The open C7 is one of those.
                    bool seventh = chord.Pitches.Length == 4;
                    CollectionAssert.IsSubsetOf(chord.Pitches.Where((_, i) => !seventh || i != 2), heard, "a note is missing: " + Describe(chord, v));
                    Assert.AreEqual(chord.Root, lowest, "the lowest string should sound the root: " + Describe(chord, v));
                }
            }
        }

        [Test]
        public void EveryShapeCanBeFingered()
        {
            foreach (Chord chord in AllChords())
                foreach (ChordVoicing v in ChordShapes.For(chord))
                {
                    string what = Describe(chord, v);
                    Assert.LessOrEqual(v.HighestFret - v.LowestFret, 3, what);
                    Assert.LessOrEqual(v.HighestFret, 14, what);
                    int reached = 0;
                    for (var f = Finger.Index; f <= Finger.Little; f++)
                    {
                        FretNote[] pressed = v.PressedBy(f).ToArray();
                        if (pressed.Length == 0) continue;
                        Assert.AreEqual(1, pressed.Select(n => n.Fret).Distinct().Count(), "one finger on two frets: " + what);
                        Assert.GreaterOrEqual(pressed[0].Fret, reached, "crossed fingers: " + what);
                        reached = pressed[0].Fret;
                        // A barre silences or stops every string it lies on, so none of those may be open or lower.
                        foreach (FretNote under in v.Notes.Where(n => n.String > pressed[0].String && n.String < pressed.Last().String && !n.Muted))
                            Assert.GreaterOrEqual(under.Fret, pressed[0].Fret, "an open string under a barre: " + what);
                    }
                }
        }

        [Test]
        public void EasyShapesComeFirst()
        {
            Assert.AreEqual("C major x 3/3 2/2 0 1/1 0", Describe(new Chord(0, ChordType.Major), ChordShapes.For(new Chord(0, ChordType.Major))[0]));
            Assert.AreEqual("F# minor 2/1 4/3 4/4 2/1 2/1 2/1", Describe(new Chord(6, ChordType.Minor), ChordShapes.For(new Chord(6, ChordType.Minor))[0]));
        }

        [TestCase(0, ChordType.Major, "C E G")]
        [TestCase(1, ChordType.Major, "C# E# G#")]
        [TestCase(3, ChordType.Minor, "Eb Gb Bb")]
        [TestCase(10, ChordType.Seventh, "Bb D F Ab")]
        [TestCase(11, ChordType.Diminished, "B D F")]
        [TestCase(4, ChordType.Augmented, "E G# B#")]
        [TestCase(6, ChordType.Sus4, "F# B C#")]
        public void NotesAreSpelledAsInSheetMusic(int root, ChordType type, string notes) =>
            Assert.AreEqual(notes, string.Join(" ", new Chord(root, type).NoteNames));

        [Test]
        public void TheHandReachesEveryShape()
        {
            GuitarNeckShape classical = GuitarNeckShape.Standard;
            classical.StringSpreadAtNut = 0.043f;
            classical.StringSpreadAtBridge = 0.058f;
            classical.ScaleLength = 0.650f;
            var report = new List<string>();
            var frame = new HandFrame(Side.Left);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int solved = 0;
            foreach (GuitarNeckShape shape in new[] { GuitarNeckShape.Standard, classical })
                foreach (Chord chord in AllChords())
                    foreach (ChordVoicing v in ChordShapes.For(chord))
                    {
                        ChordHandSolver.Solve(shape, v).Pose(frame);
                        solved++;
                        string what = Describe(chord, v);
                        for (var f = Finger.Index; f <= Finger.Little; f++)
                        {
                            int tip = (int)HandJoints.Tip(f);
                            if (v.PressedBy(f).Any())
                            {
                                Vector3 want = ChordHandSolver.PressPoint(shape, v, f) + Vector3.up * ChordHandSolver.TouchHeight;
                                Vector3 off = frame.Joints[tip].position - want;
                                float most = v.PressedBy(f).Count() > 1 ? 6f : 3f;
                                if (off.magnitude * 1000f > most) report.Add($"{off.magnitude * 1000f:0.0} mm {f} {what}");
                            }
                            else if (frame.Joints[tip].position.y < 0.011f && frame.Joints[tip].position.x > -shape.StringSpreadAtNut * 0.5f - 0.004f) report.Add($"unused {f} touches the strings, {frame.Joints[tip].position.y * 1000f:0.0} mm {what}");
                            for (int j = tip - 2; j <= tip; j++)
                                if (frame.Joints[j].position.y < 0.002f && Mathf.Abs(frame.Joints[j].position.x) < 0.02f) report.Add($"{f} joint {tip - j} inside the neck {what}");
                        }
                        for (var j = HandJoint.ThumbProximal; j <= HandJoint.ThumbTip; j++)
                        {
                            // The back of the neck is about half an ellipse, 22 mm deep.
                            Vector3 p = frame[j].position;
                            float across = p.x / (shape.StringSpreadAtNut * 0.5f + 0.003f), deep = p.y / 0.022f;
                            if (across * across + deep * deep < 1f) report.Add($"{j} inside the neck {what}");
                        }
                    }
            Debug.Log($"CHORD_SOLVE {clock.Elapsed.TotalMilliseconds / solved:0.0} ms each, {solved} solved, {report.Count} problems");
            Assert.IsEmpty(report, string.Join("\n", report.Take(40)));
        }
    }
}
