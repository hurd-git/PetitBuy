# /// script
# requires-python = ">=3.11"
# dependencies = ["fonttools==4.69.1"]
# ///
"""从 1.0.0 的完整开源字体生成内嵌子集。普通编译不需要 Python。"""

import argparse
import hashlib
import io
from pathlib import Path
import subprocess
import unicodedata

from fontTools import subset
from fontTools.ttLib import TTFont

ROOT = Path(__file__).resolve().parents[1]
FONT = Path("assets/fonts/PetitBuyUI.ttf")
SOURCE_SHA256 = "2eb16841bf8172eb5df52b5c94bbd9581b01a993407df93f79f1a3e76ea59e8e"


def is_han(code):
    return unicodedata.name(chr(code), "").startswith("CJK UNIFIED IDEOGRAPH-")


def requested_codes(available):
    # 仅裁剪统一汉字，保留原有的符号、标点、兼容字符和其他文字。
    han = Path(__file__).with_name("font-han.txt").read_text(encoding="utf-8")
    required = {ord(c) for c in han if not c.isspace()}
    for path in [*ROOT.glob("src/**/*.cs"), *ROOT.glob("examples/*.txt")]:
        required.update(ord(c) for c in path.read_text(encoding="utf-8-sig") if is_han(ord(c)))
    missing = required - available
    if missing:
        print("Windows fallback:", " ".join(f"U+{u:04X}" for u in sorted(missing)))
    return (required & available) | {u for u in available if not is_han(u)}


def generate(data):
    if hashlib.sha256(data).hexdigest() != SOURCE_SHA256:
        raise ValueError("Expected the full PetitBuy UI font from 1.0.0")
    font = TTFont(io.BytesIO(data), recalcTimestamp=False)
    available = set(font.getBestCmap())
    keep = requested_codes(available)
    opts = subset.Options()
    opts.name_IDs = ["*"]
    opts.name_languages = ["*"]
    opts.name_legacy = True
    opts.notdef_outline = True
    opts.layout_features = ["*"]
    job = subset.Subsetter(options=opts)
    job.populate(unicodes=keep)
    job.subset(font)
    buffer = io.BytesIO()
    font.save(buffer)
    buffer.seek(0)
    result = TTFont(buffer)
    if set(result.getBestCmap()) != keep:
        raise ValueError("Unexpected character coverage")
    license_text = (ROOT / FONT.with_name("OFL.txt")).read_text(encoding="utf-8").strip()
    for language in (1033, 2052):
        names = result["name"]
        if names.getName(1, 3, 1, language).toUnicode() != "PetitBuy UI":
            raise ValueError("Unexpected font family")
        if names.getName(13, 3, 1, language).toUnicode().strip() != license_text:
            raise ValueError("Embedded font license mismatch")
    print(f"Code points {len(available)} -> {len(keep)}, bytes {len(data)} -> {len(buffer.getvalue())}")
    return buffer.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, help="Full 1.0.0 TTF instead of the Git tag")
    parser.add_argument("--check", action="store_true", help="Verify without writing the TTF")
    args = parser.parse_args()
    data = args.source.read_bytes() if args.source else subprocess.check_output(
        ["git", "show", f"1.0.0:{FONT.as_posix()}"], cwd=ROOT
    )
    output = generate(data)
    target = ROOT / FONT
    if args.check:
        if output != target.read_bytes():
            raise SystemExit("Embedded font is out of date")
    else:
        target.write_bytes(output)


if __name__ == "__main__":
    main()
