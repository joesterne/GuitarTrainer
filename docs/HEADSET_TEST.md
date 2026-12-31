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

## Reading the report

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

## Amp

The sound, the recording and the delay check were tested on a PC with made-up sound. See [AMP.md](AMP.md).

| Check | If it fails |
|---|---|
| **Play**: the riff comes from where the amp stands, and gets quieter as you move the amp away | Note whether there is no sound at all, or only the wrong direction |
| Every knob, preset and speaker clearly changes the sound, without clicks or crackling | Crackling means the smaller audio buffer is too small for the headset |
| Knobs can be turned by touch and by pointing. Try the glasses' view too. | Use the + and - buttons, and note which way was hard |
| **Record** starts at your first note, ends by itself, and your guitar sounds like a guitar | Look in the log for `GUITAR_AR_AMP microphone`. If it is missing, the quick microphone didn't open |
| **Check delay** without headphones gives nearly the same number three times | Turn up the volume. Write the number down: it decides whether Live is worth developing |
| With headphones on a cable, **Live** starts, and stops when you unplug them | If it says there are none, the headset reports them in a way the app doesn't know |
| Live doesn't crackle or drift later during five minutes | Measure the delay again afterwards |

```powershell
metavr adb logcat -d -s Unity
```
