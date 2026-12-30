# Fret overlay

Lights up finger positions on your real guitar neck. Each finger has the same colour as on the giant hands,
rings are open strings and crosses are strings you don't play.

## Set up with stickers

1. Print [guitar-stickers.pdf](guitar-stickers.pdf) at 100% on matt paper and check the 100 mm line.
2. Put two different stickers where you can see them while you look at your fretting hand: one on the
   headstock and one on the body beside the neck joint. Low-tack tape protects the finish.
3. Open **Fret overlay**, choose **With stickers**, and look at the guitar until both are found.
4. With a finger of your strumming hand, touch the nut, then fret 12, then the lower part of the body.
5. Nudge the outline until it lies on the real frets, and press **Looks right**.

This is done once per guitar. Next time the notes appear as soon as a sticker is seen. If a sticker moves,
set up again.

**Without stickers** needs only the touches, but the notes then stay where the guitar was. Press **Realign**
after you move.

## Choose your guitar

**Style** steps through acoustic, classical, electric double cut and electric single cut. It is on the first
page and while the notes are showing, and it is remembered.

| Style | Scale length | Outer strings apart at nut / bridge | Frets |
|---|---|---|---|
| Acoustic | 648 mm | 36 / 54 mm | 20 |
| Classical | 650 mm | 43 / 58 mm | 19 |
| Electric, double cut | 648 mm | 35 / 52 mm | 22 |
| Electric, single cut | 628 mm | 35 / 50 mm | 22 |

These are usual sizes, not measurements of your guitar. On the headset, the style decides how far apart the
notes sit and which frets exist. If the frets don't line up, set **Length** in the align step. Changing the
style sets the length back to that style's usual one.

## How it works

Fingertip tracking alone can't follow a moving neck, and Meta says its own QR code tracking isn't suitable
for moving objects. So the overlay looks for four small codes in the headset camera's pictures itself.

- `StickerDetector` finds the codes and measures their edges to a fraction of a pixel.
- `StickerLayout` learns where you put them, so placement needn't be exact.
- `GuitarTracker` combines sightings over time, and predicts ahead to hide the camera's delay.

Camera pictures are used only in memory on the headset. They are not saved or sent anywhere.

## What has been measured

Only in simulation on a PC, with assumed camera and headset noise. Average error at the frets was about
1.1 mm with two stickers while the guitar sways (2.6 mm at worst), and 1.6 to 1.7 mm when only one is in
view (4.4 mm at worst). Real cameras,
lighting and motion blur will be worse. See [HEADSET_TEST.md](HEADSET_TEST.md).

## Changing it

**Guitar AR > Fret overlay > Rebuild everything** regenerates the prefab, material and sticker sheet.
Camera access doesn't work in the editor or simulator, so use **Demo neck** there. It draws
a virtual guitar in the chosen style in place of a real one. **Render preview** saves pictures of it to `Builds/Previews`.
The virtual guitar is left out of headset builds, where it would cover your own.
