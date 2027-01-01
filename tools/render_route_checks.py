#!/usr/bin/env python3
"""Draw sample routes on corridor maps and reject any segment outside the rooms."""

import struct
import zlib
from collections import deque
from pathlib import Path

OUT = Path("/opt/cursor/artifacts/cc-0.1.18/route-checks")
if not OUT.parent.parent.exists():
    OUT = Path(__file__).resolve().parents[1] / "dist" / "route-checks"


def write_png(path, width, height, pixels):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    raw = b"".join(b"\x00" + bytes(pixels[y * width * 3:(y + 1) * width * 3]) for y in range(height))
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(raw, 9))
        + chunk(b"IEND", b"")
    )


def blank(width, height):
    return [[False] * width for _ in range(height)]


def fill(walk, x0, y0, x1, y1):
    for y in range(min(y0, y1), max(y0, y1) + 1):
        for x in range(min(x0, x1), max(x0, x1) + 1):
            walk[y][x] = True


def search(walk, start, goal):
    height = len(walk)
    width = len(walk[0])
    queue = deque([start])
    came = {start: None}
    while queue:
        x, y = queue.popleft()
        if (x, y) == goal:
            break
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if 0 <= nx < width and 0 <= ny < height and walk[ny][nx] and (nx, ny) not in came:
                came[(nx, ny)] = (x, y)
                queue.append((nx, ny))
    if goal not in came:
        raise AssertionError(f"no corridor path from {start} to {goal}")
    cells = []
    cursor = goal
    while cursor is not None:
        cells.append(cursor)
        cursor = came[cursor]
    cells.reverse()
    return cells


def center_run(walk, cells):
    """Shift each straight run onto the corridor midline when the shift stays open."""
    height = len(walk)
    width = len(walk[0])
    i = 1
    while i < len(cells) - 1:
        horizontal = cells[i][1] == cells[i - 1][1]
        vertical = cells[i][0] == cells[i - 1][0]
        j = i
        while j + 1 < len(cells) - 1 and (
            (horizontal and cells[j + 1][1] == cells[i][1]) or (vertical and cells[j + 1][0] == cells[i][0])
        ):
            j += 1
        if horizontal or vertical:
            span = range(height) if horizontal else range(width)
            valid = []
            for candidate in span:
                clear = True
                for x, y in cells[i:j + 1]:
                    cx, cy = (x, candidate) if horizontal else (candidate, y)
                    if not (0 <= cx < width and 0 <= cy < height and walk[cy][cx]):
                        clear = False
                        break
                if clear:
                    valid.append(candidate)
            if valid:
                best = valid[len(valid) // 2]
                shifted = [((x, best) if horizontal else (best, y)) for x, y in cells[i:j + 1]]
                before, after = cells[i - 1], cells[j + 1]
                if abs(before[0] - shifted[0][0]) + abs(before[1] - shifted[0][1]) == 1 and abs(after[0] - shifted[-1][0]) + abs(after[1] - shifted[-1][1]) == 1:
                    cells[i:j + 1] = shifted
        i = j + 1
    return cells


def collapse(points):
    kept = []
    for point in points:
        if kept and kept[-1] == point:
            continue
        kept.append(point)
        while len(kept) >= 3:
            a, b, c = kept[-3], kept[-2], kept[-1]
            if (a[0] == b[0] == c[0]) or (a[1] == b[1] == c[1]):
                kept.pop(-2)
            else:
                break
    return kept


def route(walk, start, end):
    cells = center_run(walk, search(walk, start, end))
    cells[0] = start
    cells[-1] = end
    return collapse(cells)


def render(name, walk, points):
    scale = 6
    height = len(walk)
    width = len(walk[0])
    pixels = [8] * (width * scale * height * scale * 3)
    for y, row in enumerate(walk):
        for x, open_cell in enumerate(row):
            color = (46, 62, 78) if open_cell else (8, 8, 10)
            for py in range(scale):
                for px in range(scale):
                    ix = x * scale + px
                    iy = (height - 1 - y) * scale + py
                    offset = (iy * width * scale + ix) * 3
                    pixels[offset:offset + 3] = color
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        steps = max(abs(x1 - x0), abs(y1 - y0), 1)
        for step in range(steps + 1):
            x = x0 + (x1 - x0) * step // steps
            y = y0 + (y1 - y0) * step // steps
            if not walk[y][x]:
                raise AssertionError(f"{name} segment left the room at {(x, y)}")
            ix = x * scale + scale // 2
            iy = (height - 1 - y) * scale + scale // 2
            offset = (iy * width * scale + ix) * 3
            pixels[offset:offset + 3] = [255, 196, 64]
    write_png(OUT / f"{name}.png", width * scale, height * scale, pixels)


def crossroads_to_resting():
    walk = blank(90, 40)
    fill(walk, 8, 30, 14, 36)
    fill(walk, 14, 32, 40, 36)
    fill(walk, 40, 18, 46, 36)
    fill(walk, 46, 18, 70, 22)
    fill(walk, 70, 10, 76, 22)
    fill(walk, 76, 10, 86, 14)
    return walk, (11, 34), (84, 12)


def crossroads_to_greenpath():
    walk = blank(70, 36)
    fill(walk, 6, 16, 28, 22)
    fill(walk, 28, 16, 34, 30)
    fill(walk, 34, 26, 62, 30)
    return walk, (8, 19), (60, 28)


def city_to_basin():
    walk = blank(50, 60)
    fill(walk, 20, 48, 30, 54)
    fill(walk, 23, 8, 27, 48)
    fill(walk, 23, 8, 40, 14)
    return walk, (25, 51), (38, 11)


def station_to_gardens():
    walk = blank(80, 40)
    fill(walk, 6, 16, 30, 22)
    fill(walk, 28, 16, 34, 32)
    fill(walk, 34, 28, 70, 34)
    return walk, (8, 19), (68, 31)


def kingdoms_edge_to_colosseum():
    # Camp bench on the right, tall shaft in the middle, Colosseum corridor
    # leaving the top of the shaft toward the left. The empty gap between the
    # bench and the corridor is not walkable.
    walk = blank(70, 64)
    fill(walk, 40, 28, 62, 34)   # camp bench room
    fill(walk, 28, 28, 40, 34)   # ledge into the shaft
    fill(walk, 28, 8, 34, 56)    # tall Kingdom's Edge shaft
    fill(walk, 8, 50, 34, 56)    # top exit left into the Colosseum approach
    fill(walk, 8, 50, 14, 60)    # Colosseum entrance corridor
    return walk, (58, 31), (11, 58)


def main():
    cases = {
        "crossroads-to-resting-grounds": crossroads_to_resting(),
        "crossroads-to-greenpath": crossroads_to_greenpath(),
        "city-to-basin": city_to_basin(),
        "queens-station-to-gardens": station_to_gardens(),
        "kingdoms-edge-to-colosseum": kingdoms_edge_to_colosseum(),
    }
    for name, (walk, start, end) in cases.items():
        points = route(walk, start, end)
        if name == "kingdoms-edge-to-colosseum":
            # The line must climb the shaft and leave through its top, not cut the gap.
            assert any(x <= 34 and y >= 50 for x, y in points), points
            assert all(walk[y][x] for x, y in points), points
        render(name, walk, points)
        print(name, "points", len(points), "ok")
    print("wrote", OUT)


if __name__ == "__main__":
    main()
