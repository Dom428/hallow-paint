# Hallow Paint roadmap

## 1.1 (this release)
A cleaner, calmer look matching Hallow Hub: borderless panels, quiet tool buttons with the accent only on the picked tool,
quiet toggles, calmer menus and dialogs, slim scroll bars, one zoom menu (zoom in / out, fit, actual pixels, presets).

## 1.0
Layers (4 blend modes, opacity, hide), brush / pencil / eraser / fill / line / arrow / rectangle / ellipse / text / picker /
clone / blur / pixelate, rectangle / ellipse / lasso / magic wand selections, move selection, crop, adjustments with live preview,
bicubic resize, canvas size, rotate / flip, zoom + pixel grid + rulers, unlimited undo with a memory cap, palette + recent + hex,
clipboard paste as layer / new picture, PNG / JPEG / BMP / GIF / TIFF / ICO / .hpaint, recent files, drag and drop, family pipe,
status.json, recovery on quit, crash reports, updater, per-monitor DPI.

## 1.2 - selections and transforms
- Feathered / anti-aliased selection edges; select by colour range; grow / shrink / border selection.
- Free transform of a selection or layer (scale, rotate with bicubic resampling, handles on the canvas); arrow keys nudge.
- "Move selection outline only" mode.
- Marching ants that animate (today they're static black / white).

## 1.3 - painting
- Gradient tool (linear / radial, colour to colour or to transparent).
- Brush spacing / scatter / tilt; pressure to opacity in the UI (the setting exists); a smudge tool; recolor tool.
- Multithreaded flood fill / magic wand for 8K+ pictures (today ~0.4-0.5 s).
- History panel (click a step to go back), "Fade last step".

## 1.4 - layers and effects
- More blend modes (darken, lighten, color dodge / burn, difference, hue / saturation / color / luminosity).
- Layer masks; adjustment layers (non-destructive levels / curves / hue).
- Per-channel curves and levels, auto-level; noise, vignette, outline, drop shadow effects.

## Later
- Tabs for several pictures in one window; a start page with recent pictures and thumbnails.
- WebP / AVIF / HEIC through installed Windows codecs; keep EXIF metadata on save; animated GIF frames as layers.
- Print; copy as PNG with transparency to more apps; a "Send to Hallow Capture history" action.
- Hallow Capture integration both ways: Capture's "Edit in Hallow Paint" (Paint side is done - see README) and Paint's
  "Paste last capture".
- Text on a path, editable text layers.
