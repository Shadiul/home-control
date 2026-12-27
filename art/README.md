# Artwork

The app's icon and pictures were generated with **Google Gemini**, as one set of matte 3D miniatures. The app draws
anything live over them: a light's color, a temperature, moving air.

| File | What it is |
| --- | --- |
| `icon.png` | The icon, large. The installer's pictures and the README use it. |
| `make.ps1` | Turns Gemini's full-size pictures into the app's: cuts devices out of their plain background, crops the scenes, makes the layers the app colors, and builds `icon.ico`. |
| `house.ps1` | Does the same for the house in Home's banner: the room, its lamp, the lamp's light and the window. |
| `tray.ps1` | Draws the notification-area icon: the same house in two grays that show on a dark or a light taskbar. It needs no originals. |
| `Art.cs` | The picture tools the scripts use. |
| `originals/` | Gemini's full-size pictures. They're about 35 MB, so they aren't in the repository. |

The results are in `native/Assets/Art`, and `native/Art/Pictures.cs` loads them. After changing the icon, also run
`installer/art/render.ps1`.

## Adding a picture

1. Generate it with Gemini on the web (gemini.google.com), which gives larger pictures than its command line tools. Use
   the style below, so it matches the rest. Devices and symbols go on a flat background that's easy to
   remove: pure green (#00FF00), or pure magenta (#FF00FF) for anything green or teal.
2. Save it in `originals/`, and add its name to `make.ps1`.
3. Check it at the size it's shown, in light and dark, and look closely for stray lettering or logos.

**The style, added to every prompt:**

> High-end matte 3D miniature render, smooth clay-like plastic with softly rounded edges, simple clean shapes, few
> objects, soft studio lighting. Absolutely no text, letters, numbers, logos, people or watermark.

**Device**, for example the air conditioner:

> One modern white wall-mounted split air conditioner indoor unit, seen exactly straight from the front with no
> perspective, a wide rounded rectangle about three times as wide as it is tall, centered and filling most of the width.
> Smooth plain front panel, a thin dark air outlet slot along the bottom edge, and a small blank black glossy display
> area at the lower right of the panel with nothing shown on it. The background is one perfectly flat, uniform, pure
> green color (#00FF00) with no gradient, no wall and no shadow on it.

**House**, for Home's banner. After making a new one, measure its lamp, window and air outlet again: `house.ps1` and
`native/Art/HouseArt.xaml` have their places.

> A miniature dollhouse with its roof removed, seen from above at a high three-quarter angle so you look down into one
> cozy open living room. Only the two back walls stand, left and right, meeting at the back corner; the two front sides
> are open. Thick cream walls with a dark navy blue trim along their top edges, warm wooden floor on a thick cream base.
> High on the inside of the right back wall hangs one large modern white wall-mounted split air conditioner indoor unit,
> clearly inside the room, with empty plain wall below it. On the left back wall one square window with four panes. In the
> room: one plump light gray sofa against the left wall, a small round rug, and a tall floor lamp with a large plain white
> fabric shade standing in the back corner, switched off, not glowing. One small green potted plant. Few, large, chunky
> objects, readable at a very small size. The background is one perfectly flat, uniform, pure magenta color (#FF00FF) with
> no gradient, no floor and no shadow on it.

**Symbol**, for example Heat:

> One simple 3D icon: a single rounded flame in warm orange, with a smaller lighter yellow flame shape inside it, front
> view, centered and filling most of the picture. The background is one perfectly flat, uniform, pure green color
> (#00FF00) with no gradient and no shadow on it.

**Scene**, for example Relax. Scenes for the whole home are 16:9 with the subject on the right, and scenes for a light are
square with the subject in the upper two thirds, because the card's words go over the rest:

> A miniature cozy corner in soft warm white light: one plump armchair with a cushion beside a glowing floor lamp with a
> fabric shade, brown and amber walls. The main objects are in the upper two thirds of the picture and the bottom third
> is a plain dark floor. The scene fills the whole picture edge to edge.

**Icon:**

> App icon artwork that fills the whole square edge to edge with no border, no frame and no rounded corners. Background:
> a smooth flat gradient from bright blue (#3B82F6) at the top left to teal (#14B0A6) at the bottom right. In the middle,
> seen straight from the front and filling about two thirds of the square, one very simple chunky white house with a wide
> pitched roof and thick rounded edges. In the center of its front wall, one large round opening glowing warm amber like a
> lamp, with soft light spilling onto the white wall. Bold silhouette that is still readable at very small sizes.
