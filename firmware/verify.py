"""Verify the exact, offline 840 application and optionally run ARM tests. No USB."""
from argparse import ArgumentParser
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path

from intelhex import IntelHex


BASE, END, EIP = 0x27000, 0x4931C, 0x27201
RANGES = ((0x34FC8, 0x3508C), (0x350E4, 0x35152), (0x3C2E8, 0x3C31A))
OEM_HEX = "59f1134d39f261636287c4c28f492b0819f2af850e3f094cc373e5e1d9021809"
OEM_BIN = "26f4499f5bb7b3de77539be59f5a5cc900bc5f93df7ada1894066de1ea617540"
HS2_HEX = "2f0ad9913b6541d2989af7ef9d2d346281fff6130ad524a5761cb1982d966ba2"
HS2_BIN = "51f346d3581a0b7f719388e148c2a327f3d5f11068dd8071fcd594eec211f381"


def check(ok, why):
    if not ok:
        raise ValueError(why)


def digest(blob):
    return sha256(blob).hexdigest()


def decode(raw, hex_hash, bin_hash):
    check(digest(raw) == hex_hash, "Unknown Intel HEX file, including line endings")
    h = IntelHex(StringIO(raw.decode("ascii")))
    check(h.segments() == [(BASE, END)] and h.start_addr == {"EIP": EIP},
          "Wrong memory range or entry point")
    app = h.tobinstr()
    check(len(app) == END - BASE and digest(app) == bin_hash, "Unexpected application")
    check(app[0x47E98 - BASE:0x47E9C - BASE] == bytes((0, 0, 12, 0)), "Version changed")
    return h, app


def check_diff(oem, hs2):
    check(len(oem) == len(hs2) == END - BASE and
          (digest(oem), digest(hs2)) == (OEM_BIN, HS2_BIN), "Unverified pair")
    changes = [a for a, (x, y) in enumerate(zip(oem, hs2), BASE) if x != y]
    check(len(changes) == 319 and
          all(any(left <= a < right for left, right in RANGES) for a in changes),
          "Unexpected changes")
    check(hs2[0x34E71 - BASE] == oem[0x34E71 - BASE], "Legacy LED-A found")
    return {
        "model": "R5 Ultra 840",
        "target": "wired mouse application",
        "version": "00.00.12.00",
        "base": hex(BASE), "end_exclusive": hex(END), "entry_point": hex(EIP),
        "length": len(hs2), "changed_bytes": len(changes),
        "ranges_exclusive": [[hex(a), hex(b)] for a, b in RANGES],
        "sha256": {
            "OEM_source_hex": OEM_HEX, "R5-840-OEM.bin": OEM_BIN,
            "R5-840-HS2-Fade.hex": HS2_HEX, "R5-840-HS2-Fade.bin": HS2_BIN,
        },
    }


def verify(oem_path, out, emulate=False):
    _, oem = decode(oem_path.read_bytes(), OEM_HEX, OEM_BIN)
    _, hs2 = decode((out / "R5-840-HS2-Fade.hex").read_bytes(), HS2_HEX, HS2_BIN)
    info = check_diff(oem, hs2)
    check((out / "R5-840-OEM.bin").read_bytes() == oem, "Wrong OEM binary")
    check((out / "R5-840-HS2-Fade.bin").read_bytes() == hs2, "Wrong HS2 binary")
    check(json.loads((out / "manifest.json").read_bytes()) == info, "Manifest mismatch")
    print("PASS 840 HS2 Fade and OEM. 319 changed bytes, three regions. Version 00.00.12.00.")
    if emulate:
        check(__debug__, "ARM tests require enabled assertions. Do not use python -O.")
        from tests import startup, selector, indicator, priority
        startup.compare(oem, hs2)
        selector.exercise(oem, hs2)
        indicator.run_tests(hs2)
        priority.run_tests(oem, hs2)
        print("PASS offline ARM tests. No hardware accessed.")


if __name__ == "__main__":
    p = ArgumentParser(description=__doc__)
    p.add_argument("oem", type=Path, help="Local OEM Intel HEX file")
    p.add_argument("--out", type=Path, default=Path(__file__).resolve().parent / "dist")
    p.add_argument("--emulate", action="store_true", help="Run ARM checks using Unicorn")
    args = p.parse_args()
    verify(args.oem, args.out, args.emulate)
