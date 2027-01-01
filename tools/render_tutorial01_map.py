#!/usr/bin/env python3
"""Render the clipped Tutorial_01 fixture and offline nav nodes to a PNG."""

import json
import struct
import sys
import zlib
from pathlib import Path

SCALE = 10
WIDTH = 2010
HEIGHT = 800


def main():
    fixture = Path(sys.argv[1] if len(sys.argv) > 1 else "tests/fixtures/scene-Tutorial_01.json")
    nav_path = Path(sys.argv[2] if len(sys.argv) > 2 else "tests/fixtures/tutorial01-nav.json")
    out = Path(sys.argv[3] if len(sys.argv) > 3 else "tutorial01-map.png")
    scene = json.loads(fixture.read_text())
    nav = json.loads(nav_path.read_text()) if nav_path.exists() else {"nodes": [], "path": []}
    pixels = bytearray(WIDTH * HEIGHT * 3)
    for i in range(0, len(pixels), 3):
        pixels[i] = 18
        pixels[i + 1] = 18
        pixels[i + 2] = 22

    for collider in scene.get("colliders") or []:
        if not collider.get("active") or not collider.get("enabled"):
            continue
        path_name = collider.get("path") or ""
        if "Tute Door" in path_name and "Hero_Solid" in path_name:
            bounds = collider.get("bounds") or {}
            label(pixels, path_name.split("/")[1], bounds.get("minX", 0), bounds.get("maxY", 0) + 0.4)
        bounds = collider.get("bounds") or {}
        if bounds.get("maxX", 0) < 0 or bounds.get("minX", 0) > 201:
            continue
        if bounds.get("maxY", 0) < 0 or bounds.get("minY", 0) > 80:
            continue
        color = classify(collider)
        if color is None:
            continue
        draw_collider(pixels, collider, color)

    for node in nav.get("nodes") or []:
        color = (40, 190, 70) if node.get("reachable") else (50, 90, 210)
        plot(pixels, node["x"], node["y"], color, 1)

    path = nav.get("path") or []
    for i in range(1, len(path)):
        line(pixels, path[i - 1]["x"], path[i - 1]["y"], path[i]["x"], path[i]["y"], (245, 245, 245))

    shiny = scene.get("shiny") or {}
    if shiny.get("found"):
        plot(pixels, shiny["x"], shiny["y"], (230, 190, 40), 3)

    out.parent.mkdir(parents=True, exist_ok=True)
    write_png(out, pixels)
    print(out)


def classify(collider):
    path = collider.get("path") or ""
    layer = collider.get("layer")
    if "Shiny Item" in path or path.endswith("/Chest") or path == "_Props/Chest":
        return (230, 190, 40)
    if "Cave Spikes" in path or "Stalactite" in path:
        if layer in (13, 15):
            return None
        return (210, 40, 40)
    if layer == 11:
        return (160, 60, 200)
    if "Tute Door" in path or "Breakable" in str(collider.get("components") or {}):
        return (220, 130, 30)
    if layer == 8 and not collider.get("isTrigger"):
        return (120, 120, 120)
    return None


def draw_collider(pixels, collider, color):
    bounds = collider["bounds"]
    kind = collider.get("type")
    if kind == "BoxCollider2D":
        rect(pixels, bounds["minX"], bounds["minY"], bounds["maxX"], bounds["maxY"], color)
        return
    paths = collider.get("paths") or []
    if not paths and collider.get("points"):
        paths = [collider["points"]]
    for path in paths:
        if len(path) < 2:
            continue
        for i in range(len(path)):
            a = path[i]
            b = path[(i + 1) % len(path)]
            line(pixels, a[0], a[1], b[0], b[1], color)


def rect(pixels, min_x, min_y, max_x, max_y, color):
    line(pixels, min_x, min_y, max_x, min_y, color)
    line(pixels, max_x, min_y, max_x, max_y, color)
    line(pixels, max_x, max_y, min_x, max_y, color)
    line(pixels, min_x, max_y, min_x, min_y, color)


FONT = {
    "T": ["111", "010", "010", "010", "010"],
    "U": ["101", "101", "101", "101", "111"],
    "E": ["111", "100", "110", "100", "111"],
    "D": ["110", "101", "101", "101", "110"],
    "O": ["111", "101", "101", "101", "111"],
    "R": ["110", "101", "110", "101", "101"],
    "0": ["111", "101", "101", "101", "111"],
    "1": ["010", "110", "010", "010", "111"],
    "2": ["111", "001", "111", "100", "111"],
    "3": ["111", "001", "111", "001", "111"],
    "4": ["101", "101", "111", "001", "001"],
    "5": ["111", "100", "111", "001", "111"],
    "6": ["111", "100", "111", "101", "111"],
    "7": ["111", "001", "001", "001", "001"],
    " ": ["000", "000", "000", "000", "000"],
}


def label(pixels, text, x, y):
    cx = int(round(x * SCALE))
    cy = HEIGHT - 1 - int(round(y * SCALE))
    for ch in text.upper():
        glyph = FONT.get(ch, FONT[" "])
        for row, bits in enumerate(glyph):
            for col, bit in enumerate(bits):
                if bit == "1":
                    put(pixels, cx + col, cy + row, (255, 170, 40))
        cx += 4


def plot(pixels, x, y, color, radius):
    cx = int(round(x * SCALE))
    cy = HEIGHT - 1 - int(round(y * SCALE))
    for dy in range(-radius, radius + 1):
        for dx in range(-radius, radius + 1):
            put(pixels, cx + dx, cy + dy, color)


def line(pixels, x0, y0, x1, y1, color):
    x0 = int(round(x0 * SCALE))
    y0 = HEIGHT - 1 - int(round(y0 * SCALE))
    x1 = int(round(x1 * SCALE))
    y1 = HEIGHT - 1 - int(round(y1 * SCALE))
    dx = abs(x1 - x0)
    dy = -abs(y1 - y0)
    sx = 1 if x0 < x1 else -1
    sy = 1 if y0 < y1 else -1
    err = dx + dy
    while True:
        put(pixels, x0, y0, color)
        if x0 == x1 and y0 == y1:
            break
        e2 = 2 * err
        if e2 >= dy:
            err += dy
            x0 += sx
        if e2 <= dx:
            err += dx
            y0 += sy


def put(pixels, x, y, color):
    if x < 0 or y < 0 or x >= WIDTH or y >= HEIGHT:
        return
    i = (y * WIDTH + x) * 3
    pixels[i] = color[0]
    pixels[i + 1] = color[1]
    pixels[i + 2] = color[2]


def write_png(path, pixels):
    raw = bytearray()
    stride = WIDTH * 3
    for y in range(HEIGHT):
        raw.append(0)
        raw.extend(pixels[y * stride:(y + 1) * stride])

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", WIDTH, HEIGHT, 8, 2, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(bytes(raw), 9))
    png += chunk(b"IEND", b"")
    path.write_bytes(png)


if __name__ == "__main__":
    main()
