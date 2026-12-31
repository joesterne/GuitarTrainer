using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Listening;
using GuitarAR.Songs;
using GuitarAR.Tests;
using NUnit.Framework;

namespace GuitarAR.Practice.Tests
{
    public class PracticeTests
    {
        const int Q = Song.TicksPerQuarter;

        /// <summary>120 beats a minute in 4/4, so a beat is half a second. One pitch per quarter note, 0 for a rest.</summary>
        static (PlayedSong song, Part part) Melody(params int[] pitches)
        {
            var song = new Song();
            for (int i = 0; i * 4 < pitches.Length; i++) song.Measures.Add(new Measure { Start = i * 4 * Q, Length = 4 * Q });
            song.Tempos.Add(new TempoChange(0, 120));
            var part = new Part();
            part.Tuning.AddRange(FretFinder.StandardTuning);
            for (int i = 0; i < pitches.Length; i++)
                if (pitches[i] > 0) part.Notes.Add(new Note { Start = i * Q, Duration = Q, Pitch = pitches[i], String = 1 });
            song.Parts.Add(part);
            return (new PlayedSong(song), part);
        }

        static PracticeSession Session((PlayedSong song, Part part) music, bool loop, double speed, bool wait, int first = 0, int last = -1) =>
            new PracticeSession(new PracticeSection(music.song, music.part, first, last < 0 ? music.song.Bars.Count - 1 : last), loop, speed, wait);

        /// <summary>Makes the listener hear plucks, by feeding it sound. All in one go, as times are what counts.</summary>
        static List<DetectedNote> Heard(double seconds, params (double time, int pitch)[] plucks)
        {
            var guitar = new SyntheticGuitar(seconds);
            foreach (var (time, pitch) in plucks) guitar.Pluck(time, pitch, 0.3);
            var notes = new List<DetectedNote>();
            var tracker = new NoteTracker();
            tracker.NoteStarted += notes.Add;
            tracker.Process(guitar.Samples, SyntheticGuitar.Rate);
            Assert.AreEqual(plucks.Length, notes.Count, "the test's own sound must be heard right");
            return notes;
        }

        /// <summary>Runs from 0, handing over each note 0.1 seconds after it was struck, like the real listener.</summary>
        static void Run(PracticeSession session, double until, IEnumerable<DetectedNote> notes = null, List<TimedClick> clicks = null, Action<double> eachFrame = null)
        {
            var waiting = new Queue<DetectedNote>(notes ?? Array.Empty<DetectedNote>());
            for (double now = 0; now < until; now += 1 / 72.0)
            {
                while (waiting.Count > 0 && waiting.Peek().Time + 0.1 <= now) session.Hear(waiting.Dequeue());
                session.Advance(now);
                if (clicks != null) session.Transport.TakeClicks(now, 0.2, clicks);
                eachFrame?.Invoke(now);
            }
        }

        [Test]
        public void ClicksFollowTheTimeSignature()
        {
            var song = new Song();
            song.Measures.Add(new Measure { Start = 0, Length = Q, Beats = 3, IsPickup = true });
            song.Measures.Add(new Measure { Start = Q, Length = 3 * Q, Beats = 3 });
            song.Measures.Add(new Measure { Start = 4 * Q, Length = 3 * Q, Beats = 6, BeatUnit = 8 });
            song.Tempos.Add(new TempoChange(0, 60));
            song.Tempos.Add(new TempoChange(4 * Q, 120));
            var section = new PracticeSection(new PlayedSong(song), null, 0, 2);

            // The pickup is the third beat of its bar, so it has no strong click.
            Assert.AreEqual("0 1 2 3 4 4.25 4.5 4.75 5 5.25", string.Join(" ", section.Clicks.Select(c => c.At)));
            Assert.AreEqual("Beat Bar Beat Beat Bar Beat Beat Group Beat Beat", string.Join(" ", section.Clicks.Select(c => c.Accent)));
            Assert.AreEqual("-5 -4 -3 -2 -1", string.Join(" ", section.CountIn(0).Select(c => c.At)));
            Assert.AreEqual("Bar Beat Beat Bar Beat", string.Join(" ", section.CountIn(0).Select(c => c.Accent)));
            Assert.AreEqual(2.5, section.CountIn(2)[0].At, 1e-6, "one bar of eighth notes at the new tempo");
        }

        [Test]
        public void KnowsWhereItIsInRepeatedMusic()
        {
            var (_, part) = Melody(64, 64, 64, 64, 65, 65, 65, 65);
            var song = new Song();
            song.Measures.Add(new Measure { Start = 0, Length = 4 * Q, RepeatPlays = 2 });
            song.Measures.Add(new Measure { Start = 4 * Q, Length = 4 * Q });
            song.Tempos.Add(new TempoChange(0, 120));
            song.Tempos.Add(new TempoChange(2 * Q, 60));
            var played = new PlayedSong(song);
            Assert.AreEqual(3, played.Bars.Count);
            for (int bar = 0; bar < 3; bar++)
                foreach (int beat in new[] { 0, 1, 3 })
                {
                    int tick = song.Measures[played.Bars[bar].Measure].Start + beat * Q;
                    double seconds = played.SecondsAt(bar, tick);
                    Assert.AreEqual(bar, played.BarAt(seconds));
                    Assert.AreEqual(tick, played.TickAt(bar, seconds), 1);
                }
            Assert.AreEqual(8, new PracticeSection(played, part, 0, 1).Steps.Count, "the repeat is played, the last bar is left out");
        }

        [Test]
        public void SlowLoopClicksEvenlyAcrossTheSeam()
        {
            PracticeSession session = Session(Melody(64, 0, 0, 0, 65, 0, 0, 0, 67, 0, 0, 0), true, 0.5, false, 1, 1);
            session.Start(0, 1);
            var clicks = new List<TimedClick>();
            Run(session, 20, null, clicks);
            for (int i = 1; i < clicks.Count; i++) Assert.AreEqual(1.0, clicks[i].Time - clicks[i - 1].Time, 1e-6, "half speed makes a beat a second");
            for (int i = 0; i < clicks.Count; i++) Assert.AreEqual(i % 4 == 0 ? Accent.Bar : Accent.Beat, clicks[i].Accent);
            Assert.AreEqual(20, clicks.Count, 1);
            Assert.AreEqual(65, session.Upcoming(20).Notes[0].Pitch, "stays in its bar");
            Assert.AreEqual(1, session.Transport.Locate(20).bar);
        }

        [Test]
        public void GradesEachTimeRoundEvenWhenTheFirstNoteIsEarly()
        {
            var music = Melody(64, 0, 67, 0);
            PracticeSession session = Session(music, true, 1, false);
            session.Start(0, 0);
            double start = session.Transport.TimeOf(0);
            var results = new List<PassResult>();
            session.PassFinished += results.Add;
            // The second time round begins 0.1 seconds early, and has a wrong second note.
            var notes = Heard(8, (start, 64), (start + 1, 67), (start + 1.9, 64), (start + 3, 69), (start + 4, 64), (start + 5, 67));
            Run(session, start + 6.8, notes);

            Assert.AreEqual(3, results.Count);
            Assert.AreEqual("2 1 2", string.Join(" ", results.Select(r => r.Grade.Correct)));
            Assert.AreEqual("0 1 0", string.Join(" ", results.Select(r => r.Grade.WrongPitch)));
            Assert.AreEqual("0 0 0", string.Join(" ", results.Select(r => r.Grade.Extra)));
            Assert.AreEqual(1, results[0].Speed);
        }

        [Test]
        public void EndsWithoutALoopAndCanStartInTheMiddle()
        {
            PracticeSession session = Session(Melody(64, 0, 0, 0, 67, 0, 0, 0), false, 1, false);
            session.Start(0, 1);
            PassResult result = null;
            session.PassFinished += r => result = r;
            double start = session.Transport.TimeOf(session.Transport.StartedAt);
            Run(session, start + 3, Heard(6, (start, 67)));
            Assert.IsTrue(session.IsFinished);
            Assert.AreEqual(1, result.Grade.Judged, "the bar that was left out isn't missed");
            Assert.AreEqual(1, result.Grade.Correct);
            Assert.AreEqual(1, result.FirstBar);
            Assert.IsNull(session.Upcoming(start + 3));
        }

        [Test]
        public void WaitsForTheRightNoteThenGoesOnFromWhenItWasStruck()
        {
            PracticeSession session = Session(Melody(64, 67, 0, 0), false, 1, true);
            session.Start(0, 0);
            double start = session.Transport.TimeOf(0);
            var clicks = new List<TimedClick>();
            var outcomes = new List<NoteOutcome>();
            PassResult result = null;
            session.StepJudged += (pass, step, outcome) => outcomes.Add(outcome);
            session.PassFinished += r => result = r;
            DetectedNote mistake = null;
            bool held = false;
            // On time, then a wrong note, then the right one two seconds late.
            Run(session, start + 5.5, Heard(9, (start, 64), (start + 1.5, 65), (start + 2.5, 67)), clicks, now =>
            {
                if (now > start + 2.0 && now < start + 2.4)
                {
                    held |= session.Transport.IsHeld(now);
                    mistake = session.LastMistake;
                    Assert.AreEqual(0.5, session.Transport.Position(now), 1e-6);
                }
            });
            Assert.IsTrue(held);
            Assert.AreEqual(65, mistake.Midi);
            Assert.AreEqual(new[] { NoteOutcome.Correct, NoteOutcome.WrongPitch }, outcomes);
            Assert.IsTrue(session.IsFinished);
            Assert.IsTrue(result.Waited);
            Assert.AreEqual(1, result.Grade.Correct);
            Assert.AreEqual(1, result.Grade.Extra);

            // No clicks while it waited. Then they go on half a second after the note, not after the app knew.
            double[] times = clicks.Select(c => c.Time - start).Where(t => t > -0.01).ToArray();
            Assert.AreEqual(4, times.Length);
            Assert.AreEqual(0.5, times[1], 0.02);
            Assert.AreEqual(3.0, times[2], 0.03);
            Assert.AreEqual(3.5, times[3], 0.03);
        }

        [Test]
        public void PlayingInTimeIsNeverHeldUp()
        {
            PracticeSession session = Session(Melody(64, 67, 64, 67), true, 1, true);
            session.Start(0, 0);
            double start = session.Transport.TimeOf(0);
            var clicks = new List<TimedClick>();
            var plucks = Enumerable.Range(0, 12).Select(i => (start + i * 0.5 + (i % 3 - 1) * 0.03, i % 2 == 0 ? 64 : 67)).ToArray();
            int passes = 0;
            session.PassFinished += r =>
            {
                passes++;
                Assert.AreEqual(4, r.Grade.Correct);
            };
            Run(session, start + 6, Heard(9, plucks), clicks);
            Assert.AreEqual(3, passes);
            for (int i = 1; i < clicks.Count; i++) Assert.AreEqual(0.5, clicks[i].Time - clicks[i - 1].Time, 1e-6);
        }

        [Test]
        public void NothingCountsDuringTheCountIn()
        {
            PracticeSession session = Session(Melody(64, 67, 0, 0), false, 1, true);
            session.Start(0, 0, 3);
            Assert.AreEqual(3, session.Transport.TimeOf(0), 1e-6);
            Run(session, 2, Heard(3, (1, 64)));
            Assert.AreEqual(64, session.Upcoming(2).Notes[0].Pitch);
        }

        [Test]
        public void AnOctaveHiddenByARingingStringDoesNotGetThePlayerStuck()
        {
            // E2, then E4, which the listener takes for another E2.
            PracticeSession session = Session(Melody(40, 64, 0, 0), false, 1, true);
            session.Start(0, 0);
            double start = session.Transport.TimeOf(0);
            Run(session, start + 0.9, Heard(5, (start, 40), (start + 0.5, 40)));
            Assert.IsNull(session.Upcoming(start + 0.9), "both notes are done");

            // Without a ringing string, the wrong octave is simply wrong.
            session = Session(Melody(64, 0, 0, 0), false, 1, true);
            session.Start(0, 0);
            Run(session, start + 0.9, Heard(5, (start, 52)));
            Assert.AreEqual(64, session.Upcoming(start + 0.9).Notes[0].Pitch);
            session.Skip(start + 0.9);
            Assert.IsNull(session.Upcoming(start + 0.9));
        }

        [Test]
        public void AnyStrumDoesForAChord()
        {
            var music = Melody(64, 67, 0, 0);
            music.part.Notes.Insert(1, new Note { Start = 0, Duration = Q, Pitch = 60, String = 2 });
            music.part.Notes.Add(new Note { Start = 2 * Q, Duration = Q, Pitch = 60, String = 2, Techniques = Technique.Dead });
            PracticeSession session = Session(music, false, 1, true);
            Assert.AreEqual("Chord Single Unjudged", string.Join(" ", session.Transport.Section.Steps.Select(s => s.Kind)));
            session.Start(0, 0);
            double start = session.Transport.TimeOf(0);

            var guitar = new SyntheticGuitar(4).Pluck(start, 60, 1).Pluck(start, 64, 1);
            var strums = new StrumDetector();
            var tracker = new NoteTracker();
            var struck = new List<double>();
            strums.Strummed += struck.Add;
            tracker.PitchRead += strums.Hear;
            tracker.Process(guitar.Samples, SyntheticGuitar.Rate);
            Assert.AreEqual(1, struck.Count, "one strum");
            Assert.AreEqual(start, struck[0], 0.05);

            session.HearStrum(struck[0]);
            Assert.AreEqual(67, session.Upcoming(start).Notes[0].Pitch);
            session.HearStrum(struck[0] + 0.5);
            Assert.AreEqual(67, session.Upcoming(start).Notes[0].Pitch, "a single note needs the right pitch");
        }

        [Test]
        public void EveryBundledSongCanBePractised()
        {
            foreach (SongEntry entry in SongLibrary.List(SongShelf.Classics).Concat(SongLibrary.List(SongShelf.Exercises)))
            {
                Song song = entry.Load();
                var played = new PlayedSong(song);
                var section = new PracticeSection(played, song.GuitarPart, 0, played.Bars.Count - 1);
                Assert.Greater(section.Steps.Count, 0, entry.Title);
                Assert.IsTrue(section.Steps.Zip(section.Steps.Skip(1), (a, b) => a.At < b.At).All(ok => ok), entry.Title);
                Assert.Less(section.Steps.Last().At, section.Length, entry.Title);
            }
        }
    }
}
