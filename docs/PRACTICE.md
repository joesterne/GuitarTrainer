# Practice tools

Loops a few bars of the chosen song, slows them down, clicks a metronome, and can wait until you play the
right note.

![The practice panel](images/practice.png)

It has been tested on a PC only, with made-up guitar sound. What to check on a headset is
[at the end](#check-on-a-headset).

## Use it

1. Choose a song in **Songs**, then open **Practice** in the menu.
2. Choose the first and last bar. Hold a button to step quickly. Bars are numbered like in the sheet music.
3. Set the speed, from 25% to 150% of the written tempo.
4. Press **Play**. You get at least three seconds and a count-in of one bar to get your hands on the guitar.

| Setting | Does |
|---|---|
| **Loop** | Plays the bars round and round, without a gap. Off: plays them once. |
| **Wait for me** | Stops at each note until you play it, then goes on from there |
| **Metronome** | Clicks each beat, with a stronger first beat. The count-in always clicks. |
| **Click only** | A plain metronome without a song, from 30 to 240 beats a minute |

While it plays, the settings are hidden and the tab moves past the yellow line. Notes turn green when they were
right and orange when they were wrong or missed. **Stop** stays at that bar, so you can go on from there or
start again. After each round, the panel says how many notes were right and on time.

It works together with the other modes. With **Sheet music** open, a bar moves through the music and the pages
turn by themselves. With **Fret overlay** open, the next note lights up on your real neck.

## Limits

- **You don't hear the song.** Only the metronome sounds. Playing the song's other parts is a separate feature.
- Only single notes are checked. Chords stay grey, and in **Wait for me** any strum moves on from one.
- Grace notes and muted notes are shown at most, never checked.
- Timing is only judged after **Listening check** has measured your headset's sound delay.
- When a low string still rings, the app can mistake a note for the same note an octave or two lower. **Wait for
  me** then lets it pass, so that you don't get stuck. **Skip note** is there for everything else.
- The bars and the part are not remembered when you close the mode. The other settings are.

## For developers

`Assets/GuitarAR/Practice` holds what other features can use, and `Assets/GuitarAR/Modes/Practice` the panel.

| Class | Does |
|---|---|
| `PracticeSection` | The bars being practised: what is struck when, and where the beats fall |
| `SongTransport` | Where the music is now: speed, looping, count-in, and holding at a note |
| `PracticeSession` | Compares what is heard with the section, and decides when to go on |
| `Metronome` | Plays clicks at exact times, too high for the note listener to hear |

```csharp
SongTransport music = SongTransport.Current;                  // Null when nothing is being practised.
var (bar, tick) = music.Locate(GuitarListener.Now);           // Where it is, for a cursor.
double time = music.TimeOf(position);                         // When a position is reached, to plan sound ahead.
```

- **A backing band** can plan its notes with `TimeOf`, as `TakeClicks` does for the metronome. It must not plan
  past `Hold`, must follow `Speed`, and has to drop what it planned when `Jumped` is raised.
- **Progress history** can keep each `PassResult` from `PracticeSession.PassFinished`. Its fields are plain, for
  `JsonUtility`.

The prefab is generated: change `Editor/PracticeToolsBuilder.cs`, then run **Guitar AR > Modes > Build Practice
prefab**.

## Check on a headset

| Check | If it fails |
|---|---|
| The panel is readable, its buttons work by touch, and playing never presses **Stop** | Note which button, and where your hand was |
| While playing, the tab strip doesn't cover the sheet music or the guitar | Note which one it covers |
| The clicks are easy to hear over the guitar, and the first beat stands out | They are pitched very high on purpose. Note whether any are missing. |
| Clicks never count as notes: let it play a bar in **Wait for me** without touching the guitar | Note what the panel says it heard |
| **Wait for me** goes on promptly after the right note, on every string | Note which notes it didn't accept |
| It moves on when you strum a chord, but not when you talk or tap your foot | The strum detector needs adjusting |
| The clicks stay even while you play along in **Wait for me** | Run **Listening check** first, then compare |
| With **Sheet music** open, the bar is where you hear the beat | Note whether it is early or late |
| With `metavr device fov-sim enable`, the panel fits in view when you look down a little | Note which side is cut off |
