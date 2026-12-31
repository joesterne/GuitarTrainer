# Sheet music

Shows the chosen song as notes, tab or both, in a box that you can put anywhere in the room.

![Greensleeves as notes and tab](images/sheet-music.png)

It has been tested on a PC only. What to check on a headset is in [HEADSET_TEST.md](HEADSET_TEST.md).

## Use it

1. Choose a song in **Songs**, then open **Sheet music** in the menu.
2. Move the box. Up close, pinch or grab it anywhere. From afar, point at the light bar under it and pinch.
   The page itself can't be dragged from afar, because holding a pick looks like a pinch.
3. Let go. The box stays there, level and turned towards you.
4. Hold it with both hands and pull to resize it, or use **Smaller** and **Bigger**.
5. Press **Lock** to keep it from being moved by accident while you play.

**Back** and **Next** turn pages. The next button changes between notes with tab, notes only and tab only.
The one after it shows another part of the song. The app remembers the size and the view. The place is not
remembered: opening the mode puts the box in front of you again.

## Limits

- Pages turn by themselves only while **Practice** plays the song. See [PRACTICE.md](PRACTICE.md).
- MIDI files hold no note values, so the app works out the rhythm. It writes one voice, without ringing notes.
- Several grace notes before the same note are drawn as one chord.
- Letters that the app's font lacks are left out of titles and lyrics.

## For developers

`Assets/GuitarAR/Modes/SheetMusic` holds everything. A song passes through these steps:

| Class | Does |
|---|---|
| `MidiNotation` | Turns loose MIDI timing into note values and rests |
| `Score` | Decides staff positions, accidentals, stems, beams and tuplets |
| `SheetLayout` | Places it on lines and pages, on a background thread. `Lines` says where every moment is. |
| `SheetCursor` | Finds the place on the page where the practice tools are in the song |
| `SheetPageView` | Draws a page as one mesh |
| `SheetGrab` | Moves and resizes the box |

The prefab is generated: change `Editor/SheetMusicBuilder.cs`, then run **Guitar AR > Modes > Build Sheet music
prefab**. **Render Sheet music previews** writes pictures to `Builds/Previews`, including one at the field of view
of Meta VR Glasses.
