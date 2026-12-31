#!/usr/bin/env python3
"""Offline checks for room-shaped map paths and the City route to Shade Soul."""

import json
import struct
import zlib
from collections import defaultdict, deque
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "dist" / "room-path-check.png"


def load_graph():
    logic = json.loads((ROOT / "CompletionistsCompass/Resources/route-logic.json").read_text())
    adj = defaultdict(set)
    for item in logic["transitions"].values():
        target = item.get("target")
        if target:
            adj[item["scene"]].add(target.split("[")[0])
    return adj


def shortest(adj, start, goal):
    prev = {start: None}
    queue = deque([start])
    while queue:
        node = queue.popleft()
        if node == goal:
            break
        for nxt in sorted(adj[node]):
            if nxt not in prev:
                prev[nxt] = node
                queue.append(nxt)
    if goal not in prev:
        return []
    path = []
    cursor = goal
    while cursor is not None:
        path.append(cursor)
        cursor = prev[cursor]
    path.reverse()
    return path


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
        return []
    cells = []
    cursor = goal
    while cursor is not None:
        cells.append(cursor)
        cursor = came[cursor]
    cells.reverse()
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


def remove_spurs(points):
    points = list(points)
    changed = True
    while changed and len(points) >= 3:
        changed = False
        for i in range(1, len(points) - 1):
            if points[i - 1] == points[i + 1]:
                del points[i:i + 2]
                changed = True
                break
    return collapse(points)


def orthogonal(points):
    return all(a[0] == b[0] or a[1] == b[1] for a, b in zip(points, points[1:]))


def stays_open(walk, points):
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        if x0 == x1:
            step = 1 if y1 >= y0 else -1
            for y in range(y0, y1 + step, step):
                if not walk[y][x0]:
                    return False
        elif y0 == y1:
            step = 1 if x1 >= x0 else -1
            for x in range(x0, x1 + step, step):
                if not walk[y0][x]:
                    return False
        else:
            return False
    return True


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


def render(cases):
    scale = 8
    gap = 2
    width = sum(len(case[0][0]) * scale + gap for case in cases) + gap
    height = max(len(case[0]) for case in cases) * scale + gap * 2
    pixels = [20] * (width * height * 3)
    origin = gap
    for walk, path in cases:
        for y, row in enumerate(walk):
            for x, open_cell in enumerate(row):
                color = (70, 90, 120) if open_cell else (12, 12, 16)
                for py in range(scale):
                    for px in range(scale):
                        ix = origin + x * scale + px
                        iy = gap + (len(walk) - 1 - y) * scale + py
                        offset = (iy * width + ix) * 3
                        pixels[offset:offset + 3] = color
        for (x0, y0), (x1, y1) in zip(path, path[1:]):
            steps = max(abs(x1 - x0), abs(y1 - y0), 1)
            for step in range(steps + 1):
                x = x0 + (x1 - x0) * step // steps
                y = y0 + (y1 - y0) * step // steps
                ix = origin + x * scale + scale // 2
                iy = gap + (len(walk) - 1 - y) * scale + scale // 2
                offset = (iy * width + ix) * 3
                pixels[offset:offset + 3] = [255, 210, 70]
        origin += len(walk[0]) * scale + gap
    write_png(OUT, width, height, pixels)


def room(rows):
    return [[cell == "#" for cell in row] for row in rows]


def fill_silhouette(walk):
    """Match RoomPath.FillSilhouette: close outline gaps, then fill the interior."""
    height = len(walk)
    width = len(walk[0])
    closed = [[False] * width for _ in range(height)]
    for y in range(height):
        for x in range(width):
            if not walk[y][x]:
                continue
            for oy in (-1, 0, 1):
                for ox in (-1, 0, 1):
                    nx, ny = x + ox, y + oy
                    if 0 <= nx < width and 0 <= ny < height:
                        closed[ny][nx] = True

    exterior = [[False] * width for _ in range(height)]
    queue = deque()

    def seed(x, y):
        if 0 <= x < width and 0 <= y < height and not closed[y][x] and not exterior[y][x]:
            exterior[y][x] = True
            queue.append((x, y))

    for x in range(width):
        seed(x, 0)
        seed(x, height - 1)
    for y in range(height):
        seed(0, y)
        seed(width - 1, y)
    while queue:
        x, y = queue.popleft()
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            seed(nx, ny)

    filled = [[not exterior[y][x] for x in range(width)] for y in range(height)]
    if all(all(row) for row in filled):
        return closed
    return filled


def main():
    adj = load_graph()
    upper = ["Ruins1_02", "Ruins1_01", "Ruins1_17", "Ruins1_06", "Ruins1_31", "Ruins1_31b"]
    lower = ["Ruins1_02", "Ruins1_03", "Ruins1_05c", "Ruins1_05", "Ruins1_31", "Ruins1_31b"]
    found = shortest(adj, "Ruins1_02", "Ruins1_31b")
    assert found in (upper, lower), found
    assert len(found) == 6
    assert "Ruins1_23" not in found
    assert found[-2:] == ["Ruins1_31", "Ruins1_31b"]

    # L-shaped room: the path must turn, stay inside, and not cut the corner.
    bend = room([
        "........",
        ".####...",
        ".####...",
        ".####...",
        ".######.",
        ".######.",
        "........",
    ])
    bend_path = collapse(search(bend, (1, 5), (4, 1)))
    assert bend_path[0] == (1, 5) and bend_path[-1] == (4, 1)
    assert orthogonal(bend_path) and stays_open(bend, bend_path)
    assert len(bend_path) >= 3

    # Room with a downward shaft. Entry and pin are on the upper corridor.
    # The path must not drop into the shaft and come back.
    shaft = room([
        "..........",
        ".########.",
        ".########.",
        "....##....",
        "....##....",
        "....##....",
        "..........",
    ])
    shaft_path = collapse(search(shaft, (1, 2), (8, 2)))
    assert shaft_path == [(1, 2), (8, 2)], shaft_path
    assert all(y == 2 for _, y in shaft_path)

    # Pin just outside the open area snaps to the nearest open cell, then the
    # drawn finish is an orthogonal step rather than a diagonal.
    pin_room = room([
        "......",
        ".####.",
        ".####.",
        ".####.",
        "......",
    ])
    snapped = (4, 3)
    pin_path = collapse(search(pin_room, (1, 3), snapped))
    assert pin_path[-1] == snapped
    assert orthogonal(pin_path) and stays_open(pin_room, pin_path)

    # Out-and-back spur down a corridor is removed.
    spur = remove_spurs([(0, 2), (4, 2), (4, 0), (4, 2), (6, 2)])
    assert spur == [(0, 2), (6, 2)], spur

    # Tall shaft drawn as an outline. Left and right doors sit on the bottom.
    # An outline-only mask walks up one side and down the other. The filled
    # silhouette must cross near the bottom instead.
    outline = room([
        "........",
        ".######.",
        ".#....#.",
        ".#....#.",
        ".#....#.",
        ".#....#.",
        ".#....#.",
        ".#....#.",
        ".#....#.",
        ".##..##.",
        "........",
    ])
    outline_path = collapse(search(outline, (1, 9), (6, 9)))
    outline_climb = max(y for _, y in outline_path) - min(y for _, y in outline_path)
    assert outline_climb >= 6, outline_path

    filled = fill_silhouette(outline)
    filled_path = collapse(search(filled, (1, 9), (6, 9)))
    assert filled_path[0] == (1, 9) and filled_path[-1] == (6, 9), filled_path
    assert orthogonal(filled_path) and stays_open(filled, filled_path)
    climb = max(y for _, y in filled_path) - min(y for _, y in filled_path)
    assert climb <= 1, filled_path
    assert filled_path == [(1, 9), (6, 9)], filled_path

    # Queen's Station bench. The Mantis Lever in Fungus2_18 opens the gate
    # back to the stag bench. Closed, the gate is only usable from Fungus2_18.
    # Open, the bench route to the lower right goes straight through it
    # instead of climbing out through Fungus2_01 and Fungus2_03.
    closed = shortest(adj, "Fungus2_02", "Fungus2_18")
    assert closed == ["Fungus2_02", "Fungus2_01", "Fungus2_03", "Fungus2_18"], closed
    lever_side = defaultdict(set)
    for scene, targets in adj.items():
        lever_side[scene].update(targets)
    lever_side["Fungus2_18"].add("Fungus2_02")
    from_lever = shortest(lever_side, "Fungus2_18", "Fungus2_02")
    assert from_lever == ["Fungus2_18", "Fungus2_02"], from_lever
    still_closed = shortest(lever_side, "Fungus2_02", "Fungus2_18")
    assert still_closed == ["Fungus2_02", "Fungus2_01", "Fungus2_03", "Fungus2_18"], still_closed
    lever_side["Fungus2_02"].add("Fungus2_18")
    shortcut = shortest(lever_side, "Fungus2_02", "Fungus2_18")
    assert shortcut == ["Fungus2_02", "Fungus2_18"], shortcut

    # Kingdom's Edge camp bench to the Colosseum. The real door is the top of
    # the tall shaft, then left into the approach corridor.
    colosseum = shortest(adj, "Deepnest_East_11", "Deepnest_East_09")
    assert colosseum == ["Deepnest_East_11", "Deepnest_East_04", "Deepnest_East_07", "Deepnest_East_08", "Deepnest_East_09"], colosseum

    # Bottom of the Abyss, heading east to Shade Cloak. The lighthouse is a
    # side room off the void sea, not the way through.
    cloak = shortest(adj, "Abyss_12", "Abyss_10")
    assert cloak == ["Abyss_12", "Abyss_06_Core", "Abyss_16", "Abyss_09", "Abyss_10"], cloak
    assert "Abyss_Lighthouse_room" not in cloak
    assert "Abyss_04" not in cloak

    render([(bend, bend_path), (shaft, shaft_path), (pin_room, pin_path), (filled, filled_path)])
    print("route", " -> ".join(found))
    print("rendered", OUT)
    print("ok")


if __name__ == "__main__":
    main()
