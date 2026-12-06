#!/usr/bin/env python3
"""Convert the source number GIFs into PNG frame sets for the clock extension."""

import json
import shutil
import sys
from pathlib import Path

from PIL import Image, ImageSequence

DIGITS = "0123456789"


def main() -> int:
    if len(sys.argv) > 1:
        source = Path(sys.argv[1]).expanduser()
    else:
        source = Path.home() / "Documents" / "rule34 numbers gif"

    root = Path(__file__).resolve().parent.parent
    frames_dir = root / "assets" / "frames"
    manifest_path = root / "assets" / "digits.json"

    if not source.is_dir():
        print(f"source directory not found: {source}", file=sys.stderr)
        return 1

    shutil.rmtree(frames_dir, ignore_errors=True)
    frames_dir.mkdir(parents=True)

    manifest = {"width": 0, "height": 0, "digits": {}}

    for digit in DIGITS:
        gif_path = source / f"{digit}.gif"
        if not gif_path.is_file():
            print(f"missing {gif_path}", file=sys.stderr)
            return 1

        out_dir = frames_dir / digit
        out_dir.mkdir()
        delays = []
        size = None

        with Image.open(gif_path) as image:
            for index, frame in enumerate(ImageSequence.Iterator(image)):
                rgba = frame.convert("RGBA")
                size = rgba.size
                rgba.save(out_dir / f"{index:02d}.png", optimize=True)
                delays.append(int(frame.info.get("duration", 100)))

        manifest["width"], manifest["height"] = size
        manifest["digits"][digit] = {
            "frames": len(delays),
            "delays": delays,
        }

    manifest_path.write_text(
        json.dumps(manifest, indent=2, ensure_ascii=False) + "\n",
        encoding="utf-8",
    )
    print(f"wrote {manifest_path} ({sum(d['frames'] for d in manifest['digits'].values())} frames)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
