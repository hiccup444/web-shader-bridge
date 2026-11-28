from pathlib import Path
import sys

from PIL import Image


def check_cards(path):
    with Image.open(path) as screenshot:
        image = screenshot.convert("RGB")
    groups = [[], [], []]
    for y in range(image.height):
        for x in range(image.width):
            r, g, b = image.getpixel((x, y))
            for index, (color, other, third) in enumerate(((g, r, b), (b, r, g), (r, g, b))):
                if color > 180 and max(other, third) < 60:
                    groups[index].append((x, y))
    centers = []
    for points in groups:
        if len(points) <= 1000:
            raise ValueError(f"Missing color card in {path}")
        centers.append(tuple(round(sum(p[i] for p in points) / len(points)) for i in (0, 1)))
    heights = [y for _, y in centers]
    if not centers[0][0] < centers[1][0] < centers[2][0] or max(heights) - min(heights) >= 10:
        raise ValueError(f"Expected green, blue and red cards in a row in {path}: {centers}")
    print(path, image.size, [len(group) for group in groups], centers)


for project in map(Path, sys.argv[1:]):
    check_cards(project / "browser.png")
    firefox = project / "firefox.png"
    if firefox.exists():
        check_cards(firefox)
