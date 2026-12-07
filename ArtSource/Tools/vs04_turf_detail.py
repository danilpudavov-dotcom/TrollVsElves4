"""Generate a tileable turf, earthen aggregate and petal detail map in Blender."""

from pathlib import Path

import bpy
import numpy as np


ROOT = Path(__file__).resolve().parents[2]
SIZE = 512
RANDOM = np.random.default_rng(41342)


def noise(cells):
    lattice = RANDOM.random((cells, cells))
    sample = np.arange(SIZE) * cells / SIZE
    low = sample.astype(int)
    high = (low + 1) % cells
    t = sample - low
    t = t * t * (3 - 2 * t)
    near = lattice[low[:, None], low] * (1 - t) + lattice[low[:, None], high] * t
    far = lattice[high[:, None], low] * (1 - t) + lattice[high[:, None], high] * t
    return near * (1 - t[:, None]) + far * t[:, None]


def stamp(channel, x, y, angle, length, width, gain, blade=False):
    reach = int(np.ceil(max(length, width))) + 2
    ix = np.arange(-reach, reach + 1)
    dx, dy = np.meshgrid(ix, ix)
    longitudinal = (dx * np.cos(angle) + dy * np.sin(angle)) / length
    across = (-dx * np.sin(angle) + dy * np.cos(angle)) / width
    if blade:
        across -= .75 * longitudinal * longitudinal
        edge = np.abs(across) / np.maximum(.25, 1 - longitudinal * .82)
        coverage = np.clip((1 - edge) * 2.8, 0, 1)
        coverage *= np.clip((1 - np.abs(longitudinal)) * 4.5, 0, 1)
    else:
        r = (longitudinal ** 2 + across ** 2) ** .5
        coverage = np.clip((1 - r) * 3, 0, 1) * (.8 + .2 * np.clip(across, -1, 1))
    channel[np.ix_((y + ix) % SIZE, (x + ix) % SIZE)] += gain * coverage


def packed_clay(cells):
    sites = RANDOM.uniform(.16, .84, (cells, cells, 2))
    grid = np.arange(SIZE) * cells / SIZE
    x, y = np.meshgrid(grid, grid)
    ix, iy = x.astype(int), y.astype(int)
    nearest = np.full((SIZE, SIZE), np.inf)
    next_nearest = nearest.copy()
    for dz in range(-1, 2):
        for dx in range(-1, 2):
            column, row = ix + dx, iy + dz
            site = sites[row % cells, column % cells]
            distance = np.hypot(x - column - site[..., 0], y - row - site[..., 1])
            next_nearest = np.minimum(next_nearest, np.maximum(nearest, distance))
            nearest = np.minimum(nearest, distance)
    seam = 1 - np.clip((next_nearest - nearest) / .16, 0, 1)
    return .065 * (1 - nearest) - seam ** 1.8 * .185


def build():
    grass = .49 + (noise(12) - .5) * .22 + (noise(41) - .5) * .11
    soil = .5 + (noise(17) - .5) * .20 + (noise(41) - .5) * .13 + (noise(103) - .5) * .13
    soil += packed_clay(12) * (.44 + .56 * noise(6))
    seeds = np.zeros_like(soil)

    for _ in range(1750):
        x, y = RANDOM.integers(0, SIZE, 2)
        angle = RANDOM.uniform(0, 2 * np.pi)
        for i in range(3):
            step = i - 1
            stamp(grass, x + 2 * step, y + abs(step), angle + .45 * step,
                  RANDOM.uniform(2.4, 6), RANDOM.uniform(1, 1.85), RANDOM.uniform(.055, .185), True)
    for _ in range(2900):
        x, y = RANDOM.integers(0, SIZE, 2)
        gain = RANDOM.uniform(-.10, .12)
        stamp(soil, x, y, RANDOM.uniform(0, np.pi), RANDOM.uniform(1.3, 4.1),
              RANDOM.uniform(1, 2.6), gain)
    for _ in range(72):
        x, y = RANDOM.integers(0, SIZE, 2)
        stamp(seeds, x, y, RANDOM.uniform(0, np.pi), 1.4, 1.05, RANDOM.uniform(.4, 1))

    image = bpy.data.images.new("VS04 Turf Detail", SIZE, SIZE, alpha=False)
    image.colorspace_settings.name = "Non-Color"
    pixels = np.stack((grass, soil, seeds, np.ones_like(soil)), axis=-1).clip(0, 1)
    image.pixels.foreach_set(np.ascontiguousarray(pixels, dtype=np.float32).ravel())
    image.file_format = "PNG"
    output = ROOT / "VS01/Assets/_Game/Art/Environment/VS04TurfDetail.png"
    image.save(filepath=str(output))
    print(output, SIZE, SIZE)


if __name__ == "__main__":
    build()
