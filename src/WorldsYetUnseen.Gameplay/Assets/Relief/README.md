# Relief of real massifs

Height maps for the mountains of Summit Sea. Each shows about 12.5 km of a real range.

| File | Range | Center (north, west) | 3DEP tile |
| --- | --- | --- | --- |
| `teton.relief.br` | Teton Range, Wyoming | 43.735, 110.84 | n44w111 |
| `shuksan.relief.br` | Mount Shuksan, Washington | 48.80, 121.60 | n49w122 |
| `yosemite.relief.br` | Yosemite Valley, California | 37.745, 119.52 | n38w120 |
| `whitney.relief.br` | Mount Whitney, California | 36.60, 118.33 | n37w119 |
| `glacier.relief.br` | Glacier National Park, Montana | 48.78, 113.72 | n49w114 |

**Source:** U.S. Geological Survey, National Geospatial Program, 3D Elevation Program, 1/3 arc-second DEM. Data of the USGS are in
the public domain in the United States.

**Made from it:** the part of 24 km around each center, resampled to 20 m, then the square with the greatest relief in it,
resampled to 448 by 448 points that stand 28 m apart. The valley floor is 0 and 2,250 m above it is the full height. Taller
ranges are scaled to it. A light sharpening replaces what the spline of the engine smooths.

**Format:** Brotli over 13 bit heights. Each value is the difference to left + above - diagonal, zigzag coded, first all low
bytes, then all high bytes. The ground of saved worlds depends on every bit, so a file may never change.
