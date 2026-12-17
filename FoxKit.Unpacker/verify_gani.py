"""Compare the unpacker's legacy GANI files with the source MTAR tracks (Python 3.10+)."""
import csv
import sys
from functools import lru_cache
from collections import Counter, defaultdict
from pathlib import Path
from struct import unpack_from


def u(data, at):
    return unpack_from("<I", data, at)[0]


def unit_offsets(data, at):
    return [at + u(data, at + 20 + 4 * i) for i in range(u(data, at))]


def nodes(data):
    assert u(data, 0) == 201106130 and u(data, 8) == len(data)
    root = u(data, 4)
    assert u(data, root) == 3933341002
    motion = root + u(data, root + 24)
    assert u(data, motion) == 143688520
    at = motion + u(data, motion + 24)
    result = {}
    previous = 0
    while at:
        parent, _, back, forward = unpack_from("<4i", data, at + 20)
        assert at + parent == motion
        assert (at + back if back else 0) == previous
        payload = at + u(data, at + 12)
        assert payload + u(data, at + 16) <= len(data)
        result[u(data, at)] = payload
        previous, at = at, at + forward if forward else 0
    return result


def compare_mini(source, row, end_events, gani):
    offset, size, points, point_size = unpack_from("<IHHH", source, row + 8)
    children = nodes(gani)
    at = children[3337172921]
    assert u(gani, at + 12) == u(source, offset)
    event = u(source, row + 24)
    if event:
        assert gani[children[371357229]:] == source[event:end_events[event]]
    else:
        assert 371357229 not in children
    if point_size:
        p = offset + points * 16
        dest = children[494270195]
        assert gani[dest:dest + point_size * 16] == source[p:p + point_size * 16]
    layout = u(source, 20) + 16
    flags = offset + 8 + 8 * source[offset + 5]
    cursor = (flags + u(source, layout) + 3) & ~3
    targets = {}
    for i, (shared, unit) in enumerate(zip(unit_offsets(source, layout), unit_offsets(gani, at), strict=True)):
        assert source[shared:shared + 5] == gani[unit:unit + 5]
        assert source[flags + i] == gani[unit + 5]
        for j in range(gani[unit + 4]):
            segment = unit + 8 + j * 8
            meta = shared + 12 + j * 8
            assert source[meta:meta + 3] == gani[segment + 4:segment + 7]
            assert source[cursor] == gani[segment + 7]
            delta = u(source, cursor) >> 8
            target = u(gani, segment)
            assert bool(delta) == bool(target)
            if delta:
                targets[cursor + delta] = segment + target
            cursor += 4
    end = offset + size * 16
    for original, rebuilt in sorted(targets.items(), reverse=True):
        assert source[original:end] == gani[rebuilt:rebuilt + end - original]
        end = original


@lru_cache(maxsize=10)
def read_archive(path):
    return path.read_bytes()


def verify(root):
    z = root / "Z"
    paths = {}
    with (root / "Stats" / "MTAR.tsv").open(encoding="utf-8") as table:
        for row in csv.DictReader(table, delimiter="\t"):
            paths[int(row["hash"], 16)] = row["path"].removeprefix("/Assets/").lstrip("/")
    with (root / "Stats" / "SQAR.tsv").open(encoding="utf-8") as table:
        loose = {int(row["hash"], 16) for row in csv.DictReader(table, delimiter="\t")
                 if row["path"].endswith(".gani")}
    sources = defaultdict(list)
    for file in z.rglob("*.mtar"):
        data = file.read_bytes()
        if not data:
            continue
        mini = bool(data[19] & 16)
        stride = 32 if mini else 16
        rows = range(32, 32 + stride * u(data, 4), stride)
        event_offsets = sorted({u(data, r + 24) for r in rows} | {len(data)}) if mini else []
        ends = dict(zip(event_offsets, event_offsets[1:]))
        for r in rows:
            code = unpack_from("<Q", data, r)[0]
            sources[code].append((file, r, ends))
    assert paths.keys() == sources.keys()
    counts = Counter()
    for code, relative in paths.items():
        candidates = [z / relative, z / "_variants/MGO" / relative, z / "_variants/TPP" / relative]
        files = [f for f in candidates if f.exists()]
        assert files, relative
        for file in files:
            gani = file.read_bytes()
            for source, row, ends in sources[code]:
                data = read_archive(source)
                try:
                    if data[19] & 16:
                        compare_mini(data, row, ends, gani)
                        counts["rebuilt"] += 1
                    else:
                        start, size = unpack_from("<II", data, row + 8)
                        assert gani == data[start:start + size]
                        counts["original"] += 1
                    break
                except (KeyError, AssertionError):
                    continue
            else:
                # A loose SQAR animation can take precedence over a packed version.
                nodes(gani)
                if code not in loose or len(files) == 1:
                    raise ValueError(f"No matching MTAR for {file}")
                counts["loose"] += 1
    print(len(paths), "distinct codes", dict(counts))
    assert counts["loose"] <= len(loose)


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run with assertions enabled")
    sys.exit(verify(Path(sys.argv[1])))
