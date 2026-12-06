"""Verify the Groundwork GLB cooker against both checked-in WYU Boulder 01 LODs."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import struct
import subprocess


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def write_fixture(source, destination, triangle_limit):
    original = source.read_bytes()
    magic, version, vertices, indices = struct.unpack_from("<4sIII", original)
    if (magic, version) != (b"WORB", 1) or not vertices or not indices:
        raise ValueError(f"Invalid WORB fixture {source.name}")
    if indices % 3 or indices // 3 > triangle_limit or len(original) != 16 + 12 * vertices + 4 * indices:
        raise ValueError(f"Unexpected geometry size for {source.name}")

    # The cooker canonically writes positive zero. Apply that rule to positions only.
    normalized = bytearray(original)
    for offset in range(16, 16 + 12 * vertices, 4):
        if struct.unpack_from("<I", normalized, offset)[0] == 0x80000000:
            struct.pack_into("<I", normalized, offset, 0)
    payload = bytes(normalized[16:])
    topology_offset = 12 * vertices
    positions = [struct.unpack_from("<3f", normalized, 16 + 12 * vertex) for vertex in range(vertices)]
    document = {
        "asset": {"version": "2.0"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"mesh": 0}],
        "meshes": [{"primitives": [{"attributes": {"POSITION": 0}, "indices": 1}]}],
        "buffers": [{"byteLength": len(payload)}],
        "bufferViews": [
            {"buffer": 0, "byteOffset": 0, "byteLength": topology_offset},
            {"buffer": 0, "byteOffset": topology_offset, "byteLength": 4 * indices},
        ],
        "accessors": [
            {"bufferView": 0, "componentType": 5126, "count": vertices, "type": "VEC3",
             "min": [min(position[axis] for position in positions) for axis in range(3)],
             "max": [max(position[axis] for position in positions) for axis in range(3)]},
            {"bufferView": 1, "componentType": 5125, "count": indices, "type": "SCALAR"},
        ],
    }
    encoded = json.dumps(document, separators=(",", ":"), allow_nan=False).encode("utf-8")
    encoded += b" " * (-len(encoded) % 4)
    header = struct.pack("<4sII", b"glTF", 2, 28 + len(encoded) + len(payload))
    destination.write_bytes(header + struct.pack("<I4s", len(encoded), b"JSON") + encoded
                            + struct.pack("<I4s", len(payload), b"BIN\0") + payload)
    return bytes(normalized), indices // 3


def round_trip(cooker, source, work, artifact, identity, license_expression, triangle_limit):
    runs = []
    for root in (work / "first", work / "second"):
        root.mkdir(exist_ok=True)
        fixture = root / f"{artifact}.glb"
        expected, triangles = write_fixture(source, fixture, triangle_limit)
        cooked = root / artifact
        subprocess.run([str(cooker), str(fixture), str(cooked), identity, license_expression], check=True)
        cut = json.loads((cooked / "manifest.json").read_text(encoding="utf-8"))
        if cut.get("parser") != {"name": "SharpGLTF.Core", "version": "1.0.7"}:
            raise ValueError(f"Unexpected reviewed parser identity for {artifact}")
        if cut.get("dependencyGraphVersion") != 1 or cut["source"]["sha256"] != sha256(fixture.read_bytes()):
            raise ValueError(f"Incorrect source or dependency graph provenance for {artifact}")
        geometry = cut["primitives"][0]["geometry"]
        filename = geometry["file"]
        digest = sha256(expected)
        if re.fullmatch(r"[0-9a-f]{64}\.worb", filename) is None or filename != f"{digest}.worb":
            raise ValueError(f"Invalid geometry filename for {artifact}")
        if (geometry["sha256"] != digest or geometry["bytes"] != len(expected)
                or (cooked / filename).stat().st_size != len(expected)):
            raise ValueError(f"Incorrect declared geometry identity or size for {artifact}")
        if (cooked / filename).read_bytes() != expected:
            raise ValueError(f"Cooked geometry differs from verified WORB on {artifact}")
        runs.append({path.relative_to(cooked).as_posix(): sha256(path.read_bytes())
                     for path in cooked.rglob("*") if path.is_file()})
    if runs[0] != runs[1]:
        raise ValueError(f"Cooked outputs differ between directories on {artifact}")
    return {"triangles": triangles, "sourceSha256": sha256(source.read_bytes()),
            "normalizedWorbSha256": sha256(expected), "glbSha256": sha256(fixture.read_bytes()), "outputs": runs[0]}


def construction_fixture(work):
    h = 0.125
    corners = [(-h, -h, -h), (h, -h, -h), (-h, h, -h), (h, h, -h),
               (-h, -h, h), (h, -h, h), (-h, h, h), (h, h, h)]
    faces = [(0, 2, 3, 1), (4, 5, 7, 6), (0, 4, 6, 2), (1, 3, 7, 5), (0, 1, 5, 4), (2, 6, 7, 3)]
    vertices = [corners[corner] for face in faces for corner in face]
    indices = [first + index for first in range(0, 24, 4) for index in (0, 1, 2, 0, 2, 3)]
    target = work / "construction-block.worb"
    target.write_bytes(struct.pack("<4sIII", b"WORB", 1, len(vertices), len(indices))
                       + b"".join(struct.pack("<3f", *vertex) for vertex in vertices)
                       + struct.pack("<36I", *indices))
    return target


def verify(cooker, asset_root, work, embed):
    provenance = json.loads((asset_root / "manifest.json").read_text(encoding="utf-8"))
    entries = {item["file"]: item for item in provenance["assets"]}
    results = []
    for lod, limit in enumerate((2500, 500)):
        name = f"boulder_01_lod{lod}.bin"
        entry = entries[name]
        source = asset_root / name
        if sha256(source.read_bytes()) != entry["cookedSha256"].lower():
            raise ValueError(f"Boulder source hash does not match the WYU manifest: {name}")
        identity = f"WYU Boulder 01 LOD{lod} WORB round trip from {entry['sourceUrl']}"
        result = round_trip(cooker, source, work, f"lod{lod}", identity, entry["license"], limit)
        results.append({"lod": lod, **result})

    block = round_trip(cooker, construction_fixture(work), work, "construction-block",
                       "WYU 25 cm construction block geometry fixture", "CC0-1.0", 12)
    if embed is not None:
        embed.mkdir(parents=True, exist_ok=False)
        for source, name in (("lod0", "BoulderLod0"), ("lod1", "BoulderLod1"),
                             ("construction-block", "ConstructionBlock")):
            shutil.copytree(work / "first" / source, embed / name)
    cooker_files = {path.name: sha256(path.read_bytes()) for path in sorted(cooker.parent.iterdir())
                    if path.is_file() and path.suffix in (".exe", ".dll", ".json")}
    print(json.dumps({"cookerExecutableSha256": sha256(cooker.read_bytes()), "cookerFiles": cooker_files,
                      "parser": {"name": "SharpGLTF.Core", "version": "1.0.7"},
                      "boulderWorbCompatibility": results, "constructionBlockFixture": block}, indent=2))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cooker", type=Path)
    parser.add_argument("work_directory", type=Path)
    parser.add_argument("--embed", type=Path, help="write the verified packages to a new resource staging directory")
    args = parser.parse_args()
    checkout = Path(__file__).resolve().parent.parent
    assets = checkout / "src" / "WorldsYetUnseen.Client" / "Assets" / "OrbitDemo"
    work = args.work_directory.resolve()
    work.mkdir(parents=True, exist_ok=False)
    verify(args.cooker.resolve(strict=True), assets, work, args.embed)


if __name__ == "__main__":
    main()
