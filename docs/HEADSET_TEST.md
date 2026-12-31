# Headset test

Nothing here has been tried on a real headset yet. The editor and simulator use made-up hands, so they
cannot show how well tracking works around a guitar. This test answers that, in about five minutes.

## The question

A guitar neck hides part of the fretting hand from the headset's cameras. When a finger is hidden, the
headset guesses. If it guesses badly in normal playing, features that depend on exact fingertips
(the fret overlay's feedback, and coaching on finger placement) need to lean on sound instead.

## Steps

1. Install the APK, start it in a well-lit room, and allow hand tracking and passthrough.
2. Hold both hands up in view until the giant hands appear.
3. Sit with the guitar as you normally would and play. Watch for giant fingers that turn grey, jump, or
   bend wrongly. Try both views in the menu.
4. Put the guitar aside or reach over, and choose **Tracking check**. It runs six playing positions
   twice: first with standard tracking, then with Meta's Fast Motion Mode. Each has 5 seconds to get
   ready and 10 seconds of playing.
5. Find the newest report, then copy it to the PC from the project folder, using its real name:

```powershell
metavr files ls "/sdcard/Android/data/com.joesterne.guitararpractice/files/TrackingReports"
metavr files pull "/sdcard/Android/data/com.joesterne.guitararpractice/files/TrackingReports/tracking-DATE-TIME.csv"
```

## The listening check

This answers a second question: does the headset hear a guitar well enough? Headset microphones are made
for speech, and their noise suppression may cut off or fade a ringing string. It takes about a minute.

1. Tune the guitar first, sit in a quiet room, and choose **Listening check** in the menu.
2. Follow the panel: stay quiet, pluck each open string and let it ring, then pluck the A string with the clicks.
3. Copy the report and the recording to the PC. The recording holds everything the microphone heard
   during the check, so don't add it to this public repository.

```powershell
metavr files ls "/sdcard/Android/data/com.joesterne.guitararpractice/files/ListeningReports"
metavr files pull "/sdcard/Android/data/com.joesterne.guitararpractice/files/ListeningReports/listening-DATE-TIME.csv"
metavr files pull "/sdcard/Android/data/com.joesterne.guitararpractice/files/ListeningReports/listening-DATE-TIME.wav"
```

| Result | What it suggests |
|---|---|
| All six strings right, each ringing for 2 seconds or more | Listening works as planned |
| Right notes, but ringing for well under a second | Noise suppression is fading the strings. Attacks can be graded, held notes can't |
| Low strings missing or an octave off | The microphone loses low sound. The detector needs adjusting with the recording |
| Little or nothing heard | Try a less processed Android microphone source, or a plugged-in microphone |

## Reading the tracking report

Each row is one hand in one position. `tracked` and the finger columns are shares of time, from 0 to 1.

These limits are starting guesses, to be adjusted after the first test:

| Fretting hand while playing chords | What it suggests |
|---|---|
| Fingers mostly above 0.8, jitter below 2 mm | Fingertip features are worth building as planned |
| Fingers 0.5 to 0.8 | Use hands for the general shape, and sound to decide whether a note was right |
| Fingers below 0.5, or many dropouts | The giant fretting hand needs help from sound or from known chord shapes |

High confidence is the headset's own opinion. It does not prove that a fingertip is on the right string,
so also trust what you see. Compare the `fast_strum` rows to choose between standard and Fast Motion Mode.

## Fret overlay

Print [guitar-stickers.pdf](guitar-stickers.pdf) at 100% and set up as in [FRET_OVERLAY.md](FRET_OVERLAY.md).
The PC tests use simulated camera pictures. These are the things only a headset can show:

| Check | If it fails |
|---|---|
| The app asks for camera access, and **With stickers** finds two stickers within a few seconds | If none are ever found, the picture may arrive mirrored or upside down. Note the message on the panel. |
| The outline lies on the real frets after setup, within about 2 mm | Use the align buttons, and note which way it was off |
| It still lies there after you lean left and right with the guitar still | The camera position or lens values are off |
| Notes stay on their frets while you play and sway. Film it if you can. | Trailing behind means the time correction is wrong. Trembling means the smoothing is too weak. |
| Setup again takes no time after the app is restarted | The saved guitar was not found |
| With the right **Style** chosen, notes sit on the strings and not between them, from fret 1 to 12 | That style's string spacing doesn't suit your guitar. Note which way it was off. |
| Dim evening light, and a glossy guitar | Stickers lost. Note how dark it was. |
| The app still feels smooth with the overlay open | Searching pictures costs too much on the headset |
| **Without stickers** puts the notes within about 5 mm | Fingertip tracking is too rough for this fallback |

## Also check

- Text on the menu is readable, and its buttons work by touch and by pointing and pinching.
- Playing never presses a menu button by accident.
- The app feels smooth, and the giant hands don't lag noticeably behind yours.
- The view on Meta VR Glasses, imitated on a Quest: `metavr device fov-sim enable`, and `disable` afterwards.

## Songs

- **Songs** opens within reach, its text is readable, and it doesn't cover the guitar or the menu.
- Choosing a classic shows its details within a second.
- After **My files** has been pressed once, copying a file as described in [SONGS.md](SONGS.md) works, and
  the app can list and open it. If it is listed but can't be opened, the headset isn't letting the app read
  files that a computer put there.
- Whether the same folder can also be reached by dragging files in Windows Explorer.
- Try one real Guitar Pro file of each version you have.

## Chord library

The hand poses are worked out by the app, not recorded from a guitarist, and were only checked on a PC.

- The panel sits beyond the guitar, is readable, and can be pressed without putting the guitar down.
- Playing never presses it by accident.
- The giant chord hand and its neck fit in view without turning your head, also with `metavr device fov-sim enable`.
- Try it in both views from the menu, and check which one is easier to copy.
- Hold C, G, D, F and B7 yourself and compare. Note any finger that sits differently from how you would play it.
- With **Fret overlay** open as well, the same notes appear on the real neck.

## Sheet music

Choose a song first, then open **Sheet music**. See [SHEET_MUSIC.md](SHEET_MUSIC.md).

- The notes and tab numbers can be read from your playing position, and thin lines don't flicker.
- You can grab the box up close, and from afar by the bar under it. It stays where you leave it and faces you.
- Two hands resize it without jumps, and letting go with one hand doesn't make it leap.
- Playing never moves the box or presses its buttons. If it does, note whether **Lock** prevents it.
- With `metavr device fov-sim enable`, the whole box still fits in view where it opens.
