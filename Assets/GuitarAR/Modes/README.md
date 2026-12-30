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
| The real guitar neck | `Context.Neck` |
| The song the player chose | `SongLibrary.Current` (reference `GuitarAR.Songs`, see `docs/SONGS.md`) |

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
