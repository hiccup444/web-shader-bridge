from pathlib import Path
from PIL import Image
import sys

for project in sys.argv[1:]:
    image = Image.open(Path(project)/"browser.png").convert("RGB")
    groups = [[], [], []]
    for y in range(image.height):
        for x in range(image.width):
            r,g,b = image.getpixel((x,y))
            for index, values in enumerate(((g,r,b),(b,r,g),(r,g,b))):
                if values[0] > 180 and max(values[1:]) < 60:
                    groups[index].append((x,y))
    centers = []
    for pts in groups:
        assert len(pts) > 1000, (project,len(pts))
        centers.append(tuple(round(sum(p[i] for p in pts)/len(pts)) for i in (0,1)))
    assert centers[0][0] < centers[1][0] < centers[2][0] and max(c[1] for c in centers)-min(c[1] for c in centers) < 10, centers
    print(project, image.size, [len(g) for g in groups], centers)
