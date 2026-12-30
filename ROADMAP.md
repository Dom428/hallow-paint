# Hallow Paint roadmap

## 1.8 (this release) - a new look
The Graphite look: neutral black or clean white and rounder corners. No feature change; an editor keeps its layout, so the tools, panels and
work area are where they were (no page bar: Paint has no pages).

## 1.7 - layer masks, curves and levels per channel
Layer masks: add (show everything, or from the selection), paint on them with the normal tools, turn off / on, invert, apply, delete;
they follow resize, canvas size, crop, rotate, flip, move and free transform, and are kept in .hpaint (older versions show the whole
layer). Levels and curves for RGB together or for red, green or blue alone.

## 1.6 - more blend modes, effects
Nine more blend modes (darken, lighten, colour dodge / burn, difference, hue / saturation / colour / luminosity; W3C formulas, kept in
.hpaint, older versions show them as normal). Effects with live preview, inside the selection: vignette, noise (repeatable seed),
outline and drop shadow (following the layer's transparency). Auto levels (one click, or Auto in the Levels window).
Switches, tabs and option buttons work for screen readers and other accessibility tools.

## 1.5 - editable text, gradient stops, skew / perspective / warp, animated GIFs
Editable text layers (font, size, bold / italic, alignment, colour; click the words to edit again; kept in .hpaint, flattened on
export; turned into pixels by a pixel step, with its own undo step). Multi-stop gradients (add / move / remove stops, per-stop
opacity, reverse; linear / radial). Skew, perspective and warp in the free transform (handles + typed values; bicubic on apply).
Animated GIF: frames open as layers with their delays; Layers > Animation saves layers as looping frames. Drag tabs to reorder
(and Ctrl+Shift+PageUp / PageDown).

## 1.4 - tabs, start page, formats, print
Tabs for several pictures in one window (each with its own undo and view; Ctrl+Tab, Ctrl+W, middle-click, "Move to a new
window") and a start page with recent pictures and cached thumbnails (small, hashed names; a missing file drops off the list).
WebP / HEIC / AVIF open through the codecs Windows has installed, found at run time (plain words when one is missing); HEIC also
saves where Windows has the encoder. Photo details (EXIF / GPS / XMP) kept on save for JPEG / TIFF / PNG and between JPEG and
TIFF, with a switch to strip them. Print (File > Print, Ctrl+P): fit to page or actual size, with a page preview.

## 1.3.1
Cleaner wording: Hallow's own names on everyday screens; what powers it is under Settings > About.

## 1.3 (the 1.2 list and most of the 1.3 list together)
Selections and transforms: feathered / anti-aliased selection edges (smooth ellipse and lasso, a Feather setting, Select >
Feather); select by colour range; grow / shrink / border; free transform of a selection or layer (on-canvas handles to scale and
rotate, bicubic resampling, typed width / height / angle, Enter / Esc) and of the selection outline alone; arrow keys nudge;
"move selection outline only"; marching ants that animate.
Painting: gradient tool (linear / radial, colour to colour or to transparent); brush spacing and scatter; pressure to opacity in
the UI; a smudge tool; a recolour tool; history panel (click a step to go back or forward); Edit > Fade last step.

## 1.1
A cleaner, calmer look matching Hallow Hub: borderless panels, quiet tool buttons with the accent only on the picked tool,
quiet toggles, calmer menus and dialogs, slim scroll bars, one zoom menu (zoom in / out, fit, actual pixels, presets).

## 1.0
Layers (4 blend modes, opacity, hide), brush / pencil / eraser / fill / line / arrow / rectangle / ellipse / text / picker /
clone / blur / pixelate, rectangle / ellipse / lasso / magic wand selections, move selection, crop, adjustments with live preview,
bicubic resize, canvas size, rotate / flip, zoom + pixel grid + rulers, unlimited undo with a memory cap, palette + recent + hex,
clipboard paste as layer / new picture, PNG / JPEG / BMP / GIF / TIFF / ICO / .hpaint, recent files, drag and drop, family pipe,
status.json, recovery on quit, crash reports, updater, per-monitor DPI.

## Left from the 1.3 painting list
- Brush tilt (a pen's tilt shaping the dab).
- Multithreaded flood fill / magic wand for 8K+ pictures (today ~0.4-0.5 s).

## Next - layers
- Adjustment layers (non-destructive levels / curves / hue), with masks of their own.
- Masks: view the mask alone, feather / density, unlink a mask from its layer.

## Later
- Drag tabs between windows.
- Animated GIF: onion skin and playback, smaller files (frame diffs); WebP / AVIF saving where Windows gains an encoder.
- Copy as PNG with transparency to more apps; a "Send to Hallow Capture history" action.
- Hallow Capture integration both ways: Capture's "Edit in Hallow Paint" (Paint side is done - see README) and Paint's
  "Paste last capture".
- Text on a path; per-letter styles, line spacing and kerning in text layers.
- Saved selections; angle / diamond gradients; gradient presets.
