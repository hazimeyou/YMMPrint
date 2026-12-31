"""Independent checks for synthetic writer PDFs. No supplied PDFs or baseline commits."""

import hashlib
import sys
from pathlib import Path

import pymupdf

WIDTH, HEIGHT = 65, 97
ORDER = (2, 1, 0, 2)
ALL_FRAMES = tuple(range(56))
SPLIT_ORDER = (1, 0, *ALL_FRAMES[2:])
SOLID_TONES = (255, 0)  # Real white and black frames must both survive.
BLACK = {(x, y) for x in range(25, 40) for y in range(43, 54)} | {(0, 0), (64, 96)}
ALPHA = b"\xff\x80" + b"\xff" * (WIDTH * HEIGHT - 2)


def require(condition, message):
    if not condition:
        raise ValueError(message)


def rgb(frame, k100):
    # Generate straight RGB directly. Never read the intermediate capture PNGs.
    result = bytearray()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            if (x, y) in BLACK:
                result.extend((255 if k100 else 0,) * 3)
            elif (x, y) == (1, 0):
                result.extend((0, 0, 0))  # Translucent black must stay RGB.
            elif (x, y) == (2, 0):
                result.extend((0, 0, 1))  # Opaque near-black must stay RGB.
            else:
                result.extend((x + 1, y + 1, (3 * x + 7 * y + 53 * frame) % 256))
    return bytes(result)


def stencil():
    # A zero bit draws ink. Right-pad each 65-pixel row with seven unpainted bits.
    rows = []
    for y in range(HEIGHT):
        bits = "".join("0" if (x, y) in BLACK else "1" for x in range(WIDTH))
        rows.append(int(bits + "1111111", 2).to_bytes(9, "big"))
    return b"".join(rows)


def verify_page(document, page, frame, k100, solid):
    label = f"page {page.number + 1}, frame {frame}"
    width, height = page.rect.width, page.rect.height
    require(page.rotation == 0 and abs(width - 188 * 72 / 25.4) < 0.01
            and abs(height - 263 * 72 / 25.4) < 0.01, f"{label}: page size")
    scale = (max if k100 else min)(width / WIDTH, height / HEIGHT)
    w, h = WIDTH * scale, HEIGHT * scale
    matrix = (w, 0, 0, h, (width - w) / 2, (height - h) / 2)
    images = page.get_images(full=True)
    draws = page.get_image_info()
    require(len(images) == len(draws) == 1 + int(k100), f"{label}: image count")
    for draw in draws:
        require(all(abs(a - b) < 0.001 for a, b in zip(matrix, draw["transform"], strict=True)),
                f"{label}: placement or stencil position")

    image, = [i for i in images if i[5] == "DeviceRGB"]
    require(image[2:5] == (WIDTH, HEIGHT, 8) and image[8] == "FlateDecode", f"{label}: RGB format")
    expected = bytes([SOLID_TONES[frame]]) * (WIDTH * HEIGHT * 3) if solid else rgb(frame, k100)
    require(pymupdf.Pixmap(document, image[0]).samples == expected, f"{label}: RGB samples")
    if solid:
        require(document.xref_get_key(image[0], "Mask")[0] == "null", f"{label}: unexpected mask")
        require(image[1] == 0 or pymupdf.Pixmap(document, image[1]).samples == b"\xff" * (WIDTH * HEIGHT),
                f"{label}: solid opacity")
    else:
        require(image[1] > 0 and pymupdf.Pixmap(document, image[1]).samples == ALPHA, f"{label}: opacity")
    commands = page.read_contents()
    if k100:
        mask, = [i for i in images if i[7] == "YMMPrintK100"]
        require(mask[2:5] == (WIDTH, HEIGHT, 1)
                and document.xref_get_key(mask[0], "ImageMask") == ("bool", "true")
                and document.xref_stream(mask[0]) == stencil(), f"{label}: stencil")
        require(document.xref_get_key(page.xref, "YMMPrintK100Pixels") == ("int", str(len(BLACK)))
                and b"0 0 0 1 k" in commands and b"/YMMPrintK100 Do" in commands, f"{label}: K100 ink")
    else:
        require(b"YMMPrintK100" not in commands, f"{label}: unexpected stencil")

    # Renderer hashes are compared only within this run, independent of PDF metadata.
    pixels = page.get_pixmap(colorspace=pymupdf.csRGB, alpha=False)
    center = pixels.pixel(pixels.width // 2, pixels.height // 2)
    if solid:
        require(center == (SOLID_TONES[frame],) * 3, f"{label}: solid color")
        return hashlib.sha256(pixels.samples).digest()
    # The knockout must not be painted over the stencil. Also check a colored patch
    # away from both the mask and the page boundary after rendering the page.
    require(max(center) < 100, f"{label}: missing visible black center")
    x, y = 12, 23
    sample = pixels.pixel(int(matrix[4] + (x + .5) * scale), int(matrix[5] + (y + .5) * scale))
    expected = (x + 1, y + 1, (3 * x + 7 * y + 53 * frame) % 256)
    require(sample == expected, f"{label}: color patch {sample} != {expected}")
    return hashlib.sha256(pixels.samples).digest()


def verify(path, k100, order=ORDER, *, solid=False):
    with pymupdf.open(path) as document:
        require(document.is_pdf and not document.is_repaired and len(document) == len(order),
                f"{path.name}: PDF integrity or page count (expected {len(order)})")
        renders = {}
        for page, frame in zip(document, order, strict=True):
            digest = verify_page(document, page, frame, k100, solid)
            require(renders.setdefault(frame, digest) == digest, f"{path.name}: inconsistent repeated frame")
        require(len(set(renders.values())) == len(renders), f"{path.name}: distinct frames rendered identically")
        detail = "opaque white then black" if solid else "alpha"
        print(f"PASS {path.name}: {len(document)} pages, {WIDTH * HEIGHT * len(document)} pixels, "
              f"{'K100 Fill' if k100 else 'RGB Fit'}, {detail}, order and geometry")
        return set(renders.values())


if __name__ == "__main__":
    output = Path(sys.argv[1])
    verify(output, True)
    verify(output.with_suffix(".rgb.pdf"), False)
    verify(output.with_suffix(".auto.pdf"), False, ALL_FRAMES)
    split_renders = set()
    for part, start in enumerate(range(0, len(SPLIT_ORDER), 20), 1):
        split_renders.update(verify(output.with_suffix(f".part{part}.pdf"), True, SPLIT_ORDER[start:start + 20]))
    require(len(split_renders) == len(ALL_FRAMES), "Repeated rendered page across split PDFs")
    verify(output.with_suffix(".checkpoint.pdf"), False, (1,))
    verify(output.with_suffix(".solid.pdf"), False, (0, 1), solid=True)

    verify(output.with_suffix(".replace-rgb.pdf"), False)
    verify(output.with_suffix(".replace-k100.pdf"), True)
    verify(output.with_suffix(".new-part.pdf"), False, (1,))
    verify(output.with_suffix(".replace-part1.pdf"), False, (1,))
    verify(output.with_suffix(".replace-part2.pdf"), False, (0,))
    verify(output.with_suffix(".rgb.ja.pdf"), False, (0,))
