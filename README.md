# Hallow Paint

A better MS Paint for Windows 11 - Paint.NET-lite, gamer-friendly, part of the Hallow family. Layers, real brushes, selections,
adjustments with a live preview, and big pictures (8K) that stay smooth. One small exe, no install of anything else (.NET
Framework 4.8 and WPF ship with Windows), dark and light, the Hallow accent.

**New in 1.8** (a new look):
- A new look: neutral black or clean white and rounder corners, the same as the other Hallow apps. The menus, tools, panels and the picture are where they were.

**New in 1.7** (layer masks, curves and levels per channel):
- **Layer masks**: hide parts of a layer without erasing them. Add one from the Layers menu or the half-circle button under the
  layers - showing everything, or only what's selected - and paint on it with the normal tools: black hides, white shows, grey is in
  between, the eraser hides. The mask sits beside the layer in the list: click it to paint on the mask, click the layer's own
  thumbnail to go back. While you're on the mask the options bar says so and the picture has an accent frame.
- Turn a mask off and on (or Shift+click it), invert it, apply it (hidden parts are erased) or delete it; each is one undo step.
  Masks follow resize, canvas size, crop, rotate, flip, moving a whole layer and free transform, and count in merge, flatten and
  every export. `.hpaint` keeps them. A 1.6 or older Hallow Paint opens such a file but shows those layers whole.
- **Curves and Levels per channel**: a Channel list (RGB, red, green, blue) in both windows, with that channel's histogram and the
  same live preview.

**New in 1.6** (more blend modes, effects):
- **Nine more blend modes** for layers: darken, lighten, colour dodge, colour burn, difference, hue, saturation, colour and
  luminosity (13 in all), in the Layers panel and in layer properties. They work with see-through layers, merge down, flatten and
  every export; `.hpaint` keeps them. A 1.5 or older Hallow Paint opens such a file but shows those layers as normal.
- **Effects** at the end of the Adjustments menu, with the same live preview: **vignette** (darkness, clear middle, softness),
  **noise** (amount, grey or coloured grain, and a seed - the same seed always gives the same grain), **outline** (width, opacity,
  colour) and **drop shadow** (offset, blur, opacity, colour). Outline and shadow follow what's painted on the layer, so put the shape
  or text on a layer of its own. All of them stay inside the selection and are one undo step.
- **Auto levels** (Adjustments > Auto levels): stretches the darkest and brightest values in use to the full range in one click,
  keeping the colour balance. **Auto** in the Levels window sets the sliders to the same range, to look at and fine-tune.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

**New in 1.5** (editable text, multi-stop gradients, skew / perspective / warp, animated GIFs):
- **Editable text layers**: the text tool puts its words on a layer of their own (named after them, marked "Text" in the Layers
  list). Click the words later - or Layers > Edit text, or Enter - to type into them again; the bar shows and changes their font,
  size, bold / italic (Ctrl+B / Ctrl+I while typing), **alignment** (left / centre / right), smoothing and colour (the primary).
  With a text layer picked, the bar restyles it directly. Shift+click starts new text over old. The move tool and arrow keys move a
  text layer and keep it editable; so do canvas size and crop. Painting, filters or turning / resizing the picture turn it into
  plain pixels first (its own undo step "Text to pixels"), or do it yourself with Layers > Convert text to pixels. `.hpaint` keeps
  text layers editable; every other format gets them flattened into the picture.
- **Multi-stop gradients**: the gradient tool's Colours list has **Custom stops** - a strip in the bar where a click adds a stop,
  dragging moves one, dragging it off the strip (or the bin) removes it, a double-click (or the swatch) picks its colour, and each
  stop has its own **opacity**. Reverse and reset buttons; up to 16 stops, remembered in the settings. Linear or radial;
  right-drag runs it backwards.
- **Skew, perspective and warp** in the free transform (Ctrl+T): the bar picks **Scale** (as before), **Skew** (round handles on the
  edges slant them; type the angles), **Perspective** (pull each corner on its own; type the top / left edge lengths for a keystone)
  or **Warp** (a 4 x 4 grid of handles bends the picture; type a Bend % for an arc). Inside the shape moves it, arrows nudge, Enter
  applies with bicubic resampling, Esc cancels, one undo step each.
- **Animated GIFs**: opening one gives a layer per frame, each with its **frame delay** (shown in the Layers list, set in Layer
  properties). Layers > **Animation** saves the visible layers as frames (bottom first) with their delays, looping; with it off a
  GIF saves flattened as before. `.hpaint` keeps the delays.
- **Drag tabs** along the strip to reorder them (or Ctrl+Shift+PageUp / PageDown).

**New in 1.4** (tabs, a start page, more picture formats, printing):
- **Tabs**: several pictures in one window. File > New / Open, drag and drop, the pipe's `open` and Hallow Capture's "Edit in Hallow
  Paint" open a tab in the last window used (a picture that's already open just comes to the front). Each tab keeps its own picture,
  undo and zoom / scroll; an amber dot marks an unsaved one. Ctrl+Tab / Ctrl+Shift+Tab (or Ctrl+PageDown / PageUp) switch, Ctrl+W
  or a middle-click closes, right-click for "Close the others" and "Move to a new window" (File > New window opens an empty one).
- **Start page**: what a window shows with no picture (a fresh start, the last tab closed, or the "+" beside the tabs): New picture,
  Open, Paste into new picture, and your **recent pictures with thumbnails**. Thumbnails are made once, small (at most 280 x 180),
  and kept in `%APPDATA%\HallowPaint\thumbs\` under a hash (no names or folders on disk); a picture that's gone just drops off the list.
- **WebP, HEIC / HEIF and AVIF** open through the codecs Windows has installed (Microsoft's free WebP Image Extensions, HEIF Image
  Extensions + HEVC Video Extensions, AV1 Video Extension) - Hallow Paint asks Windows at run time which ones are there and says in
  plain words when one isn't installed. Saving HEIC works where Windows has the HEIF encoder; WebP and AVIF save only where Windows
  has an encoder of their own (the Store extensions only open them). Settings > About lists what this PC can do.
- **Photo details kept**: camera, date taken, location and the rest of EXIF / GPS / XMP go into the saved file when a JPEG, TIFF or
  PNG is saved in its own format, or between JPEG and TIFF (the orientation is reset to "as stored", the old embedded thumbnail
  dropped). Settings > General can turn it off to strip them. The picture's resolution (dpi) is kept too.
- **Print** (File > Print, Ctrl+P): **fit to page** (turned a quarter when that prints it bigger) or **actual size** (the picture's
  own dpi; a picture bigger than the page prints its middle), with a page preview, then Windows' print dialog.

**New in 1.3.2**: Update prompts show the full version number (e.g. v1.4.1).

**New in 1.3.1**: Cleaner wording: Hallow's own names on everyday screens; what powers it is under Settings > About.

**New in 1.3** (the 1.2 "selections and transforms" release and most of the 1.3 painting list, together):
- **Free transform** (Ctrl+T, or the move tool's "Free transform"): handles on the canvas scale (Shift keeps the ratio, Alt scales
  from the centre), the knob above the box - or anywhere outside it - turns (Shift = 15 degree steps), inside moves. Width, height
  and angle can be typed in the bar. Bicubic resampling on Apply (a plain move stays pixel-exact); Enter applies, Esc cancels,
  arrow keys nudge 1 px (Shift = 10). Works on the selection, or the layer's content when nothing is selected; Ctrl+Alt+T
  transforms just the selection's outline.
- **Better selections**: smooth (anti-aliased) ellipse and lasso edges, a Feather setting on the selection tools, and a new
  **Select** menu - colour range (soft edges, live preview), grow, shrink, border, feather (Ctrl+Alt+D), invert. Partly selected
  pixels are honoured everywhere: brushes, fill, shapes, text, adjustments, move, copy, crop.
- **Move the outline only** (a toggle on the move tool), arrow keys nudge the selected pixels (presses in a row are one undo step),
  and the **marching ants march**.
- **Gradient tool** (G): linear or radial, primary to secondary or to transparent, with opacity; drag on the canvas, Shift snaps to
  45 degrees, a right-drag swaps the colours.
- **History panel** (a tab beside Layers): every step listed - click one to go back to it, or forward again. **Edit > Fade** mixes
  the last painting or adjustment step back towards the picture before it, with a live preview.
- **Smudge** (R cycles blur / smudge / pixelate) and **Recolour** (C) tools; brush **spacing**, **scatter** and **pen pressure to
  opacity** in the brush's "..." panel. The tool options bar wraps onto a second row in narrow windows instead of clipping.

**New in 1.1:** a cleaner, calmer look matching Hallow Hub - borderless panels, quiet tool buttons (the accent only on the picked
tool), quiet toggles, calmer menus and dialogs, slim scroll bars and a zoom menu in place of the row of zoom buttons.

![main window, dark](docs/main-dark.png)

![main window, light](docs/main-light.png)

## Features

**Layers** - add, delete, duplicate, move up / down, merge down, flatten, hide / show, opacity, blend modes **normal, multiply,
screen, overlay, darken, lighten, colour dodge, colour burn, difference, hue, saturation, colour, luminosity** (the W3C compositing
formulas, straight alpha, exact to 1/255). Thumbnails, double-click for properties.

**Layer masks** - a grey picture the size of the layer: white shows, black hides. Brush, pencil, eraser, fill, gradient, shapes, clone,
blur, smudge, pixelate, recolour, move, free transform, Delete and the adjustments all work on it (a colour counts as its brightness).
Moving or transforming a whole layer takes its mask along; moving only selected pixels leaves the mask where it is. A mask made from a
selection lets the selection go. What a bigger canvas or a move uncovers follows the mask's edge: shown if most of the edge is shown,
else hidden. Applying a mask to a text layer turns the text into pixels. Copy takes the layer as its mask shows it.

**Tools** (left palette, Paint.NET-style keys)

| Tool | Key | Notes |
|---|---|---|
| Rectangle / ellipse / lasso select | S (cycles) | Ctrl adds, Alt subtracts, Ctrl+Alt intersects; or pick a mode in the tool bar. Shift = square / circle. Feather (soft edge, px); smooth (anti-aliased) ellipse / lasso edges |
| Magic wand | W | tolerance, contiguous or global, sample the layer or the whole image |
| Move selection | M | moves the selected pixels (the whole layer when nothing is selected); the selection moves with them. "Outline only" moves just the selection; arrow keys nudge (Shift = 10 px); "Free transform" opens the handles |
| Gradient | G | linear / radial, primary to secondary or to transparent, opacity; inside the selection |
| Recolour | C | paints the primary colour over the colour under the stroke's start (or the secondary colour), within a tolerance, keeping the shading and alpha |
| Brush | B | size, hardness, opacity, smooth edges; **pen pressure** (WPF stylus points, only when the pen reports pressure) scales the size. Coverage is the max of the dabs, so a 50% brush stays 50% where a stroke crosses itself |
| Pencil | P | 1 px, exactly the colour, no smoothing (Bresenham) |
| Eraser | E | to transparent, soft or hard |
| Fill | F | tolerance (largest channel difference), contiguous or global, layer or image |
| Line / arrow | O (cycles) | width, smooth edges, Shift snaps to 45 degrees |
| Rectangle / ellipse | U (cycles) | outline, fill, or fill + outline (outline = primary, fill = secondary); the outline sits inside the dragged box |
| Text | T | font, size, bold / italic, colour - **stays editable** (change any of them while typing) until committed with Ctrl+Enter, a click elsewhere or another tool; Esc cancels |
| Colour picker | K | left = primary, right = secondary; layer or image |
| Clone stamp | L | Alt+click sets the source; the offset is kept for the stroke |
| Blur / smudge / pixelate brush | R (cycles) | strength / block size; smudge drags colour along like a finger in wet paint; pixelate blocks sit on a fixed grid so strokes line up |

Left button paints with the primary colour, right button with the secondary. Every tool respects the selection - partly selected
(feathered) pixels get part of the effect. Brush-type tools have a "..." panel: spacing (the gap between dabs), scatter, and pen
pressure to size and / or opacity.

**Selections** (Select menu) - select all, deselect, invert; colour range (every pixel near a colour anywhere in the picture,
optional soft edges, add / subtract / intersect, live preview); grow, shrink and border (exact Euclidean distances, so corners
come out round and the new edge is anti-aliased; the canvas border isn't treated as an edge); feather (Gaussian). The marching
ants march (they stand still when Windows' animation effects are off) and follow a feathered edge's middle.

**Free transform** (Ctrl+T; Ctrl+Alt+T for the outline only) - scale, turn and move with handles on the canvas, or type the width,
height and angle. While dragging you see a quick preview; Apply renders with the same bicubic resampler as Image > Resize, then
turns with Catmull-Rom sampling (premultiplied, so edges don't darken). One undo step; Esc or Ctrl+Z cancels; anything else
(another tool, a menu, a layer command, saving) applies it first.

**History** - the History tab beside Layers lists every step (oldest first; undone ones in italics); click one to go back or
forward to it. Edit > Fade (or "Fade last step..." under the list) mixes the last painting / adjustment step towards the picture
before it, as a step of its own.

**Adjustments** (live preview, computed off the UI thread from a frozen copy; OK = one undo step, Cancel restores every pixel):
brightness / contrast, hue / saturation / lightness, levels (input black / white, gamma, output range, with a histogram), curves
(monotone cubic - drag, click to add, right-click to remove points) - levels and curves for RGB together or for red, green or blue
alone (the channel's own comes first, then the RGB one) -, invert, black and white (Rec. 601), sharpen (unsharp mask),
Gaussian blur (separable, premultiplied - no dark fringes next to transparency). They work on the active layer, inside the selection.
Auto levels (one click) measures red, green and blue together and leaves out the outermost 0.1% at each end.

**Effects** (Adjustments menu, same live preview): vignette (an ellipse in the selection's box, or the whole picture), noise (depends
only on the seed and the pixel's place), outline (outside the shape; the shape's edge is half the layer's strongest alpha; exact
distances, so corners are round) and drop shadow (the layer's alpha moved, blurred and laid under it). A layer with no see-through
parts has no room for an outline or a shadow - the window says so. They change the layer's pixels (not a live layer style).

**Image** - resize (bicubic Catmull-Rom with a widened filter when shrinking, so nothing aliases; bilinear; nearest for pixel art;
keep aspect; by % or pixels), canvas size with a 3 x 3 anchor, rotate 90 / 180, flip, crop to selection (non-rectangular
selections leave the outside transparent).

**View** - Ctrl+wheel zooms at the pointer (3% to 6400%), Ctrl+0 fit, Ctrl+1 actual pixels (100% = one image pixel per *screen*
pixel, also at 150% display scaling), pixel grid at 800% and up, rulers (Ctrl+Alt+R), pan with space-drag, the middle button,
the wheel / Shift+wheel.

**Undo / redo** - unlimited steps, capped only by memory (Settings > Undo: automatic = a quarter of RAM, 512 MB to 4 GB; past it
the oldest steps go first). Brush strokes keep only the 64 x 64 tiles they touched (a small stroke on 4 MP keeps ~16 KB).

**Colours** - primary / secondary (click for a hue / saturation / value picker with alpha), 24-colour palette, recent colours,
hex input (#RGB, #RRGGBB, #AARRGGBB), X swaps, D resets.

**Files** - open PNG, JPEG, BMP, GIF, TIFF, ICO, .hpaint, and WebP / HEIC / AVIF where Windows has the codec; save PNG, JPEG (quality in Settings), BMP, GIF, TIFF, **ICO**
(16, 24, 32, 48, 64, 128, 256 px - PNG inside each size, the picture fitted into a square) and **.hpaint** (layers). Saves go to a
temp file next to the target and are swapped in, so a failed save never leaves half a file. Recent files, drag and drop (on the
canvas = open, on the Layers list = add as layers), several pictures open at once (tabs, and more windows if you like; one process).

**Clipboard** - Ctrl+V pastes as a new layer (selected, Move tool ready; offers to grow the canvas if it's bigger), Ctrl+Alt+V
pastes into a new picture, Ctrl+C / Ctrl+X the selection of the layer, Ctrl+Shift+C copy merged. PNG on the clipboard keeps
transparency; a copied image file also pastes.

## The .hpaint format

A zip: `hpaint.json` (`format`, `version` 1, `app`, `width`, `height`, `active`, `layers`: `name`, `file`, `opacity` 0-255,
`blend` normal | multiply | screen | overlay, since 1.6 also darken | lighten | color-dodge | color-burn | difference | hue |
saturation | color | luminosity, `visible`; since 1.7 also `mask` (the mask's file) and `maskOff` true when it is turned off; since 1.5 also `text` for an editable text layer - `text`, `font`, `size`,
`bold`, `italic`, `color` #AARRGGBB, `align` left | center | right, `x`, `y`, `smooth` - and `delay` in ms; and `animation` at the
top), `layers/<n>.png` (straight-alpha PNG per layer, bottom first, the text drawn, not cut by its mask), since 1.7 `layers/<n>-mask.png` (grey, the size of the picture) and
`preview.png` (flattened, at most 256 px). Opening checks sizes, layer counts and entry sizes before allocating anything.

A `blend` name a version doesn't know is read as normal - nothing else is lost, and the file opens. So 1.0 to 1.5 open a 1.6 file with
its new modes shown as normal (that's why `version` stays 1: they would refuse a higher one). Saving the file again in the older
version writes "normal" for those layers. The preview picture inside the file shows the right look. Older files load unchanged.

Layer masks are the same story: 1.0 to 1.6 skip `mask` and show the whole layer, hidden parts included; saving the file again there
drops the mask. A mask that is missing, damaged or the wrong size doesn't stop the file from opening: that layer shows whole, and
Hallow Paint says so. A picture without masks is saved exactly as before.

## Command line and the Hallow family

```
HallowPaint.exe                      a window with the start page (or, if Hallow Paint is running, a new window in it)
HallowPaint.exe <picture> [...]      opens the pictures as tabs (handed to the running copy if there is one)
HallowPaint.exe --edit <picture>     the same - the form Hallow Capture uses for "Edit in Hallow Paint"
HallowPaint.exe --cmd <line>         sends one line to the running copy and prints the reply (0 ok, 1 error, 2 not running)
HallowPaint.exe --snap <folder>      developer screenshots (dark + light), nothing is opened or saved
```

Family pipe `\\.\pipe\HallowFamily.Paint.<user>` (this Windows user only, never over the network), one line in, one line out:

| Line | Reply |
|---|---|
| `ping` | `ok {"app":"Paint","version":"1.4","look":"dark"}` |
| `status` | `ok` + the same JSON as status.json |
| `open <file>` / `edit <file>` | opens the picture as a tab of the last window used (paths only come *in*, never go out) |
| `new` | a new blank picture (a tab) |
| `menu` / `invoke <id>` | Hub's menu: `new`, `paste-new`, `open`, `settings` |
| `quit` | unsaved pictures are kept in `recovery\` and reopened next start, then it exits |

`%APPDATA%\HallowPaint\status.json` - counts and states only, never a file name, folder or path: `app`, `version`, `updated`,
`running`, `windows`, `images`, `layers`, `unsaved`, `selections`, `undoSteps`, `largestMegapixels`, `look`, `lastCrash`.

Look: `%APPDATA%\Hallow\theme.json` (`mode` dark / light / system, `accent`), polled every 3 s; Paint's own Settings > Look wins.
Paint's own accent is amber `#FFB45E`. Crash reports: `%APPDATA%\HallowPaint\crashes\` (newest 20, paths and picture file names
scrubbed, never sent anywhere). Updates: GitHub releases of `Dom428/hallow-paint` (checked at most daily, asks first, checks the
zip's SHA-256, runs its Install.ps1).

### What the other Hallow apps need

- **Hallow Capture** - add an "Edit in Hallow Paint" action to the editor / history: save the capture as a PNG (Capture's own
  folder or a temp file), then start `%LOCALAPPDATA%\Programs\Hallow Paint\HallowPaint.exe --edit "<png>"` (ProcessStartInfo,
  UseShellExecute = false). If Paint is already running, the new process hands the file over the pipe and exits by itself.
  Show the action only when that exe exists (or ping the pipe). Nothing else is required; no file names ever travel over the
  pipe *out* of Paint.
- **Hallow Hub** - a tile for `Paint`: read `status.json` / `ping`, the `menu` / `invoke` items above, and `--cmd quit` /
  `quit` like the other apps. Icon: `src/hallow.ico` (amber palette).
- **Hallow Setup** - catalogue entry: repo `Dom428/hallow-paint`, release asset `HallowPaint-<version>.zip` containing the
  `package\` folder (INSTALL.bat, Install.ps1, Uninstall.ps1, README.txt, HallowPaint.exe, HallowPaint.exe.config,
  FontAwesome-LICENSE.txt), installs per user to `%LOCALAPPDATA%\Programs\Hallow Paint`, Apps entry `HallowPaint`, process
  name `HallowPaint`. Before replacing the exe: `HallowPaint.exe --cmd quit` (unsaved pictures survive).

## Open images with Hallow Paint

Hallow Paint never changes file associations or writes the registry. To make it the app for pictures: right-click a picture >
Open with > Choose another app > Hallow Paint (or "Choose an app on your PC" and pick `HallowPaint.exe`), tick "Always" - or
Windows Settings > Apps > Default apps (Settings > General has a button that opens that page). The installer only adds the
Settings > Apps uninstall entry and the shortcuts, like the other Hallow apps.

## Keyboard shortcuts

F1 in the app lists them all. Highlights: tool keys above, `[` / `]` brush size, X swap colours, D black / white,
Ctrl+Z / Ctrl+Y (Ctrl+Shift+Z), Ctrl+A / Ctrl+D / Ctrl+I select all / deselect / invert, Delete erases the selection,
Backspace fills it, Ctrl+Shift+X crop, Ctrl+R resize, Ctrl+Shift+R canvas size, Ctrl+H / Ctrl+G / Ctrl+J rotate,
Ctrl+Shift+N / Ctrl+Shift+D new / duplicate layer, Ctrl+M merge down, Ctrl+] / Ctrl+[ layer up / down, Ctrl+L levels,
Ctrl+Shift+M curves, Ctrl+Shift+U hue / saturation, Ctrl+Shift+I invert, Ctrl+Shift+G black and white, F4 layer properties,
Ctrl+T free transform (Ctrl+Alt+T the outline only; Enter applies, Esc cancels), arrow keys nudge, Ctrl+Alt+D feather.
Tabs: Ctrl+Tab / Ctrl+Shift+Tab (or Ctrl+PageDown / PageUp) next / previous, Ctrl+W close (on the start page: back to the
picture), Ctrl+Shift+PageUp / PageDown move the tab, Ctrl+P print. Text: Enter edits the picked text layer, Ctrl+Enter finishes,
Ctrl+B / Ctrl+I bold / italic while typing.

## Performance (measured by the tests, 8K = 7680 x 4320, 2 layers, 24-thread desktop)

- Only the visible part is drawn: a bitmap the size of the view (device pixels) is filled from the composite; brush strokes
  recomposite and redraw only their dirty rectangle.
- Full redraw of a 1600 x 900 view: 3.9 ms at fit, 1.0 ms at 100%, 1.1 ms at 1600% with the grid. Full composite: 10 ms.
- Brush stroke per mouse move (dabs + recomposite + view update, CPU side): 40 px brush median 0.1 ms / p95 0.2 ms;
  300 px brush median 0.8 ms / p95 1.1 ms. Ending a long stroke (undo tiles) 3-9 ms; undoing it 19 ms.
- Fill of all 33 MP: ~370 ms; magic wand ~530 ms; Gaussian blur r8 ~330 ms; bicubic resize to 4K ~50 ms. Working set ~1.8 GB
  for the test process holding the 8K picture, its undo and a few copies.
- Blend modes (1.6), full composite with a see-through layer over all 33 MP: normal 25 ms, the channel modes 35-40 ms, hue /
  saturation / colour / luminosity 70-110 ms; a 300 px brush move on a luminosity layer 0.3 ms / p95 0.4 ms.
- Effects (1.6), one preview of all 33 MP: vignette 25 ms, noise 15 ms, outline 80-100 ms, drop shadow 160 ms at blur 10 and 1.2 s at
  blur 100, auto levels' measuring 30 ms. Previews are computed off the UI thread; OK computes the last one once more on it.
- Layer masks (1.7), the same full composite: 26-30 ms without a mask, 29-31 ms with one. A 300 px brush on the mask: p95 1.6 ms a move.
- These are CPU timings; WPF then presents the updated part of the bitmap on its own render thread.

## Honest limits (vs Paint.NET / Photoshop)

- 8-bit per channel, sRGB only, no colour management (ICC profiles are ignored on open), no CMYK, no 16/32-bit or HDR.
- 13 blend modes (no soft / hard light, exclusion or dissolve); one mask per layer (no group or vector masks, no feather / density sliders for a mask, no view of the mask alone); no adjustment layers, groups, layer styles, smart objects, or non-destructive effects.
- Selections: no "refine edge" / select subject, no quick mask, no saved selections; free transform scales, turns, skews, pulls
  corners (perspective) and warps on a 4 x 4 grid (no puppet / liquify, no flip handles). No paths / pen tool, no patterns; gradients
  are linear / radial only (no angle / diamond / noise gradients).
- Brushes are round only (no textures, no pen tilt); smudge carries colour like a finger (no "finger painting" with the primary
  colour). Shapes are rasterised when committed; text stays editable on its own layer (no text on a path, no per-letter styles -
  one font, size and colour per text layer; no kerning / line-spacing controls).
- Adjustments: the ones listed; no plugins, effects are vignette, noise, outline and drop shadow (no distort or
  artistic ones), auto levels has no per-channel.
- Files: first page only of multi-page TIFF; animated GIF frames open as layers and save with their delays, but each frame is
  256 colours (Windows' encoder) and full-canvas (no frame-by-frame optimising, no onion skin or playback); no PSD; WebP / HEIC / AVIF
  only with Microsoft's Store extensions installed, and saved only where Windows has an encoder (on most PCs HEIC yes, WebP / AVIF
  no); photo details are kept only for JPEG / TIFF / PNG (not in WebP / HEIC / AVIF, BMP, GIF, ICO or .hpaint). Printing is one
  page, fit or actual size (no tiling, no print-size in cm, no colour management).
- Fill / magic wand on a whole 8K image takes ~0.4-0.5 s (single-threaded flood); global "contiguous off" is a full scan.
- Tabs drag to reorder but not between windows (right-click > "Move to a new window"); no history snapshots / branches, no macros, no plugin API.

## Build and test

```powershell
.\build.ps1           # HallowPaint.exe (+ .exe.config) with Windows' own C# compiler; also copied into package\
.\build.ps1 -Tests    # + tests\PaintTests.exe
tests\PaintTests.exe  # 800 checks; --quick skips the 8K performance section
.\HallowPaint.exe --snap snaps   # 184 screenshots (dark + light)
.\tools\gen-icons.ps1  # src\Icons.g.cs from the sibling apps' Font Awesome data + hand-drawn tool shapes
.\tools\make-icon.ps1  # src\hallow.ico
```

Tests: every tool on generated canvases with exact pixel checks (and again through the canvas's own pointer path), blend math
against the W3C formulas, compositing, undo / redo incl. the memory cap and dirty tracking, fill tolerance, magic wand,
selections, adjustments incl. the live preview, resize quality against exact references (PSNR) and anti-aliasing, file round
trips (PNG exact, BMP / TIFF exact, JPEG PSNR, GIF, .hpaint incl. broken / hostile files, ICO sizes read back by Windows),
the clipboard (a fake), 8K performance, the pipe / status.json (no names or paths), recovery, crash report scrubbing, the DPI
manifest; since 1.3 also soft selections and every tool honouring them, grow / shrink / border / feather / colour range, the free
transform (exact moves, the resize resampler for scaling, rotation keeping the amount of paint, cancel, undo, the handles through
the canvas), gradients, smudge, recolour, spacing / scatter / pressure to opacity, nudges, the marching ants, history jumps, Fade,
and older settings files; since 1.4 tabs (own undo / view each, closing, cycling, moving, recovery and status across tabs), the
start page and its thumbnail cache, codec decisions on made-up codec lists plus the live ones (passing with or without the codecs),
photo details through JPEG / TIFF / PNG saves, and the print fit maths (no printer is ever used);
since 1.6 every blend mode and effect against values worked out by hand, on see-through layers, inside soft selections, through the
live preview and undo, in .hpaint files (old, new and unknown modes) and at 8K; since 1.7 layer masks (values by hand, every tool and command, random undo /
redo runs, exports, recovery, broken files) and the per-channel levels / curves. They never touch the real clipboard, never write outside `%TEMP%\HallowPaintTest<pid>` (HALLOW_PAINT_TESTDIR - the
app refuses other paths in that mode), never write the registry, never show a window, and delete their folder file by file.

## Privacy

Everything stays on this PC. The only network use is the update check (GitHub), which asks before installing. Other Hallow apps
see counts only.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt. Per-monitor DPI v2 manifest (like Hallow
Capture 1.1).
