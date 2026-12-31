# Adding a mode

Each mode lives entirely in its own folder, so several can be built at once without conflicts.
`TrackingCheck` is a small working example.

```
Modes/Tuner/
  Runtime/GuitarAR.Modes.Tuner.asmdef     references GuitarAR.Core, plus whatever it needs
  Runtime/TunerMode.cs                    public sealed class TunerMode : PracticeMode
  Resources/GuitarARModes/Tuner.prefab    prefab with TunerMode on its root
  Tests/
```

The prefab's location is what registers it: the menu lists every prefab in a `Resources/GuitarARModes`
folder. Set its display name, menu order, and whether it is exclusive (exclusive modes close each other).

Suggested menu order: Tuner 100, Songs 150, Sheet music 200, Fret overlay 300, Chord library 350, Recording 400, Teaching 500, Jam 600.

## Rules

- Don't edit the scene, the menu or another mode. If `Core` lacks something, add it there in its own small PR.
- Create objects under your mode's own transform. They are destroyed when the mode stops.
- Undo anything else in `OnExit`: event handlers, microphone subscriptions, tracking options.
- Keep essential content within about 58 by 54 degrees of view, Meta's design area for VR Glasses.
- The player's hands are busy, so don't rely on pinches or gestures while they play. VR Glasses ship
  without controllers, so everything must work with hands.

## What `Context` gives you

| Need | Use |
|---|---|
| Hands to draw with | `Context.Hands.Get(Side.Left)` |
| Hands to measure or record | `Context.Hands.GetRaw(side)` and the `FrameUpdated` event |
| The headset's certainty per finger | `HandFrame.FingerHighConfidence` |
| Other people's or recorded hands | Fill a `HandFrame` and pass it to `GiantHand.Show` (reference `GuitarAR.Hands`) |
| The giant hands' place, to show something else there | `GiantHandStage.Current`: `Pose`, `Scale`, `View`. Set `PlayersHandsHidden` meanwhile, and undo it in `OnExit`. |
| Sound | `Context.Microphone.Listen((samples, rate) => ...)`. Never open `Microphone` directly: it is shared. |
| Which note was played, or how in tune it is | `new GuitarListener(Context.Microphone)`, see below |
| The real guitar neck | `Context.Neck` |
| The song the player chose | `SongLibrary.Current` (reference `GuitarAR.Songs`, see `docs/SONGS.md`) |

## Listening and grading

Reference `GuitarAR.Listening`. `ListeningCheck` is a complete example.

```csharp
_listener = new GuitarListener(Context.Microphone);      // OnEnter. Dispose it in OnExit.
_listener.NoteStarted += note => ...;                    // note.Name, Midi, Cents, Time, Plucked
_listener.PitchRead += reading => ...;                   // for a tuner: about 100 a second

// Times are on GuitarListener.Now, already scaled for the tempo.
_grader = new NoteGrader(notes.Select(n => new ExpectedNote(start + n.Seconds, n.Midi)));
_grader.Graded += grade => ...;                          // Outcome, Timing, TimingError, SemitonesOff, CentsOff
_listener.NoteStarted += _grader.Hear;
_grader.Advance(GuitarListener.Now);                     // every frame
GradeSummary result = _grader.Summarise();               // serializable, for progress history
```

- **Single notes only.** Expected notes that start together are `Skipped` and do not count against the player.
- A note is reported about 70 ms after it is struck, plus the microphone's own delay. `note.Time` is when it was struck.
- For "wait for the right note", use `NoteGrader.IsRightNote`. For another pass of a loop, make a new grader.
- A note can be misread while a lower string of the same name still rings. Open E4 over a ringing open E2, for
  example, is heard as E2.
- A pitch does not say which string was used. The same E4 can be played in several places.
- The listener hears everything, so music from the headset's own speakers can be taken for the guitar.
  Clicks above about 5 kHz are ignored.
- The listening check measures the device's sound delay and saves it. Until it has been run, notes seem late.

## The guitar neck

`Context.Neck` is the single shared answer to "where is the real neck?". The calibration feature calls
`Publish(pose)` and `MarkLost()`. The overlay and teaching check `IsLocated` and call
`NoteWorldPosition(string, fret)`. Only one feature should ever publish. The axes are described in
`Core/Runtime/GuitarNeck.cs`.

The `FretOverlay` mode publishes, so the neck is only located while that mode is open and set up. It is
not exclusive, so it can stay open beside yours. To choose what lights up on the real frets:

```csharp
Context.Neck.ShowNotes(new[] { new FretNote(2, 1, Finger.Index), FretNote.Mute(6) });
Context.Neck.ShowNotes(null);   // in OnExit: gives the choice back to the player
```

String 1 is the thinnest and fret 0 is an open string.
