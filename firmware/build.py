"""Reproduce the HS2 Fade application from a local OEM 840 image. No USB."""
from argparse import ArgumentParser
from io import StringIO
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

from verify import BASE, OEM_HEX, OEM_BIN, RANGES, digest, decode, check, check_diff, verify

HERE = Path(__file__).resolve().parent
LED = "f4e441a0b77d593b3e274c2b0544d6c839d968a1a8ac73fb43e4e75e75517ac7"
SELECTOR = "788b3ec968260b05225c664e5686acef69afa14802a39cda2d8d29a3d4f70503"


def text_section(obj):
    """Read one self-contained ARM ELF32 .text section. No linker or loadable overlay."""
    check(obj[:6] == b"\x7fELF\x01\x01" and struct.unpack_from("<HH", obj, 16) == (1, 40),
          "Not a little-endian ARM object")
    offset, = struct.unpack_from("<I", obj, 32)
    size, count, names = struct.unpack_from("<HHH", obj, 46)
    check(size == 40 and names < count < 150, "Bad ELF section table")
    sections = [struct.unpack_from("<10I", obj, offset + i * size) for i in range(count)]

    def content(section):
        return obj[section[4]:section[4] + section[5]]

    names = content(sections[names])
    matches = [i for i, s in enumerate(sections) if names[s[0]:].split(b"\0")[0] == b".text"]
    check(len(matches) == 1, "Expected one .text section")
    idx = matches[0]
    check(not any(s[1] in (4, 9) and s[7] == idx for s in sections), "Unresolved relocation")
    return content(sections[idx])


def assemble(stem, expected):
    with tempfile.TemporaryDirectory(prefix="r5-840-") as tmp:
        obj = Path(tmp) / (stem + ".o")
        subprocess.run(
            [sys.executable, "-m", "ziglang", "cc", "-target", "thumb-freestanding-eabi",
             "-mcpu=cortex_m4", "-mthumb", "-c", str(HERE / "src" / (stem + ".S")),
             "-o", str(obj)], check=True,
        )
        code = text_section(obj.read_bytes())
        check(digest(code) == expected, "Unexpected assembly for " + stem)
        return code


def build(oem_path, out):
    image, oem = decode(oem_path.read_bytes(), OEM_HEX, OEM_BIN)
    light = assemble("fade", LED)
    selector = assemble("selector", SELECTOR)
    boot = RANGES[0][0]
    check(len(light) == 0x353B4 - boot, "LED code layout")
    for addr in (0x35388, 0x3538C, 0x35390, 0x3539C, 0x353A0, 0x353AC, 0x353B0):
        check(light[addr - boot:addr - boot + 4] == oem[addr - BASE:addr - BASE + 4],
              "OEM literal mismatch")
    for left, right in RANGES[:2]:
        image.puts(left, light[left - boot:right - boot])
    left, right = RANGES[2]
    check(len(selector) == right - left + 4 and selector[-4:] == bytes(4), "Fn call site")
    image.puts(left, selector[:-4])  # Retain the existing dispatch call at 0x3c31a.
    hs2 = image.tobinstr()
    info = check_diff(oem, hs2)

    # Reproduce the original file byte for byte, including CRLF on non-Windows hosts.
    buf = StringIO()
    image.write_hex_file(buf, byte_count=16)
    raw = ("\r\n".join(buf.getvalue().splitlines()) + "\r\n").encode("ascii")
    check(digest(raw) == info["sha256"]["R5-840-HS2-Fade.hex"], "Serialization mismatch")
    files = {
        "R5-840-HS2-Fade.hex": raw, "R5-840-HS2-Fade.bin": hs2, "R5-840-OEM.bin": oem,
        "manifest.json": (json.dumps(info, indent=2) + "\n").encode("ascii"),
    }
    out.mkdir(exist_ok=True, parents=True)
    # Do not overwrite any supplied input or unrelated build.
    for name, data in files.items():
        dest = out / name
        check(not dest.is_symlink() and dest.resolve() != oem_path.resolve(),
              "Invalid destination " + name)
        if dest.exists():
            check(dest.read_bytes() == data, "Conflicting file, choose another --out: " + name)
    for name, data in files.items():
        dest = out / name
        if not dest.exists():
            with dest.open("xb") as stream:
                stream.write(data)
    verify(oem_path, out)


if __name__ == "__main__":
    p = ArgumentParser(description=__doc__)
    p.add_argument("oem", type=Path, help="Local OEM Intel HEX file")
    p.add_argument("--out", type=Path, default=HERE / "dist")
    args = p.parse_args()
    build(args.oem, args.out)
