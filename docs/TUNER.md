# Tuner

Choose **Tuner** in the menu, pluck one open string, and let it ring. The tuner recognises the string and
shows how far it is from its note, so your hands can stay on the guitar.

![The tuner halfway through tuning](images/tuner.png)

- **Top**: the string's note, and how far off it is in cents. 100 cents is one fret. From 100 cents it changes
  to semitones, shown as "st".
- **Meter**: left is too low, right is too high. In the green part, within 3 cents, the string is in tune.
- **Bottom**: the last result of every string, from the thickest on the left to the thinnest. A marker below
  the line is too low, above is too high. A string shows **In tune** once it has stayed there for a moment.
- **< >** changes the tuning: Standard, Drop D, Half step down, Whole step down, Open G and DADGAD. The choice is
  remembered. The songs, exercises and other modes expect standard tuning.

## New or very loose strings

The tuner picks the nearest string, so a string that is several semitones off looks like its neighbour.
Press that string at the bottom of the panel to choose it. Press it again, or press **Find string**, to go back
to automatic. If the tuner asks whether you have the right string, check before tightening: winding a string far
above its note can break it.

## Limits

- One string at a time. Keep the others quiet, because a ringing string can disturb the reading.
- It hears notes down to 45 Hz, about ten semitones below a normal low E.
- It uses A = 440 Hz.
- It was tested with made-up guitar sound only, where it was within 2 cents. How well the headset's microphone
  hears a real guitar is not known yet.

## Headset test

Kept here rather than in `HEADSET_TEST.md`. You need a tuner you trust, on a phone or clipped to the guitar.

| Check | If it fails |
|---|---|
| All six strings are recognised when plucked at a normal volume | Run the **Listening check** and keep its report |
| Each result is within 3 cents of the other tuner | Note the string and both numbers |
| The reading lasts at least two seconds, and doesn't stop while the string still rings | The headset's noise suppression is cutting it off |
| The needle is calm enough to tune by, and follows the peg without a noticeable delay | Note which of the two it is |
| Choosing a loosened string at the bottom works by touch and by pointing | Note which one failed |
| The panel is easy to read, and doesn't hide the tuning pegs, also in the glasses' view | Note where you'd rather have it |
