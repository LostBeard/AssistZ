"""Stitch a DayZ map's satellite layer tiles (s_XXX_YYY_lco, converted to PNG with DayZ Tools' ImageToPAA) and cut a pyramid of 256 px JPEG tiles for AssistZ's map page.

usage: sat_tiles.py PNG_DIR OUT_DIR --grid 32 --tile 512 --overlap 16 --levels 6 [--crop PX]

Per map, from the layer materials (2026-11-28): Chernarus and Sakhal --grid 32 --overlap 16 (512 m tiles, 480 m step); Livonia --grid 32 --overlap 16
(426.7 m tiles, 400 m step, so 0.833 m per px); Nasdara --grid 43 --overlap 64 --crop 16384 (384 m step; the grid runs 128 m past the world's east and south edges).
--crop keeps the north-west CROP x CROP px of the stitched image, the world's square when the grid is larger than the world.

Tile placement comes from the layer materials (p_*.rvmat, uvTransform): each source tile covers `tile` pixels, neighbours step by tile - 2*overlap,
s_XXX_YYY has XXX = column from the west and YYY = row from the north. Output level L has 2^L x 2^L tiles of 256 px covering the whole stitched image
(OUT_DIR/L/X_Y.jpg, Y = row from the north); the stitched image is (grid * step) px square.
"""
import argparse, os
from PIL import Image
Image.MAX_IMAGE_PIXELS = None

a = argparse.ArgumentParser()
a.add_argument("png_dir"); a.add_argument("out_dir")
a.add_argument("--grid", type=int, required=True); a.add_argument("--tile", type=int, default=512)
a.add_argument("--overlap", type=int, required=True); a.add_argument("--levels", type=int, default=6)
a.add_argument("--quality", type=int, default=80)
a.add_argument("--crop", type=int, default=0)
o = a.parse_args()
step = o.tile - 2 * o.overlap
size = o.grid * step
top = 256 << (o.levels - 1)                     # the top level's width in px
print(f"stitched {size} px, top level {top} px ({size / top:.3f} source px per output px)")
mosaic = Image.new("RGB", (size, size))
missing = 0
for x in range(o.grid):
    for y in range(o.grid):
        p = os.path.join(o.png_dir, f"s_{x:03d}_{y:03d}_lco.png")
        if not os.path.exists(p): missing += 1; continue
        t = Image.open(p).convert("RGB").crop((o.overlap, o.overlap, o.overlap + step, o.overlap + step))
        mosaic.paste(t, (x * step, y * step))
print("missing source tiles:", missing)
if o.crop:
    mosaic = mosaic.crop((0, 0, o.crop, o.crop)); print(f"cropped to the north-west {o.crop} px")
level = mosaic.resize((top, top), Image.LANCZOS)
del mosaic
total = 0
for L in range(o.levels - 1, -1, -1):
    n = 1 << L
    os.makedirs(os.path.join(o.out_dir, str(L)), exist_ok=True)
    for x in range(n):
        for y in range(n):
            f = os.path.join(o.out_dir, str(L), f"{x}_{y}.jpg")
            level.crop((x * 256, y * 256, x * 256 + 256, y * 256 + 256)).save(f, quality=o.quality, optimize=True)
            total += os.path.getsize(f)
    print(f"level {L}: {n}x{n} tiles, {total / 1e6:.1f} MB so far")
    if L: level = level.resize((level.width // 2, level.height // 2), Image.LANCZOS)
