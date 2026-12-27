"""Verify charge, low battery, Fn and temporary display priorities."""
from itertools import groupby

from unicorn import (Uc, UC_ARCH_ARM, UC_MODE_THUMB, UC_MODE_MCLASS,
                     UC_PROT_READ, UC_PROT_WRITE, UC_PROT_EXEC)
from unicorn.arm_const import (UC_CPU_ARM_CORTEX_M4, UC_ARM_REG_R4,
                               UC_ARM_REG_SP, UC_ARM_REG_PC)

RAM = 0x20000000
DARK, VIOLET, RED = "000000", "ff00ff", "ff0000"


def machine(img):
    u = Uc(UC_ARCH_ARM, UC_MODE_THUMB | UC_MODE_MCLASS)
    u.ctl_set_cpu_model(UC_CPU_ARM_CORTEX_M4)
    u.mem_map(0x27000, 0x23000, UC_PROT_READ | UC_PROT_EXEC)
    u.mem_write(0x27000, img)
    u.mem_map(RAM, 65536, UC_PROT_READ | UC_PROT_WRITE)
    return u


def wr(u, pos, value):
    u.mem_write(RAM + pos, bytes([value]) if type(value) is int else value)


def rd(u, pos, size=1):
    return int.from_bytes(u.mem_read(RAM + pos, size), "little")


def tick(u, stop=0x34F8A):
    u.reg_write(UC_ARM_REG_R4, 0)
    u.reg_write(UC_ARM_REG_SP, 0x2000FF00)
    u.emu_start(0x34FC9, stop, count=350)
    assert u.reg_read(UC_ARM_REG_PC) == stop and u.reg_read(UC_ARM_REG_SP) == 0x2000FF00
    return bytes(u.mem_read(0x20003D08, 3)).hex()


def scene(u, radio=3, charge=0, mode=1, dpi=0, fn=0, vbus=0, percent=85, flash=0):
    u.mem_write(RAM, bytes(65536))
    wr(u, 0x3204, bytes([mode, vbus]))
    wr(u, 0x3D0E, radio)
    wr(u, 0x9049, int(radio == 3))
    wr(u, 0x3AF1, charge)
    wr(u, 0x3AD0, fn)
    wr(u, 0x3AEF, percent)
    wr(u, 0x3B05, int(percent <= 15))
    wr(u, 0x6301, dpi)
    wr(u, 0x45BB, b"\x78\x45\x12")
    wr(u, 0x6319, flash)


def slices(series):
    return [(k, len(list(v))) for k, v in groupby(series)]


def state(u):
    return rd(u, 0x3D07), rd(u, 0x3232, 2)


def run_tests(stock, new):
    a, b = machine(stock), machine(new)
    for p, color in ((100, '0000ff'), (95, '0600f0'), (76, '1b00b7'), (50, '370069'), (15, '5e0000'), (6, '4d0000')):
        scene(b, percent=p)
        assert tick(b) == color
        for fn, count in [(1, 2), (0, 1)]:
            wr(b, 0x3AD0, fn)
            actual = slices(tick(b) for _ in range(650))
            assert actual == ([(DARK, 128), (VIOLET, 128)] * count +
                              [(DARK, 128), (color, 650 - 128 * (count * 2 + 1))])
    print("PASS Fn pulse duration and count at 100%, 95%, 76%, 50%, 15% and 6%")

    for phase in range(40):
        scene(b, percent=97)
        wr(b, 0x3D00, phase % 20)
        wr(b, 0x3D5A, phase // 20)
        wr(b, 0x3D0F, b"\0\0\xff")
        for fn, count in [(1, 2), (0, 1)]:
            wr(b, 0x3AD0, fn)
            seq = []
            for _ in range(710):
                wr(b, 0x3D00, rd(b, 0x3D00) + 1)
                tick(b)
                seq.append(bytes(b.mem_read(0x20003D0F, 3)).hex())
            assert sum(k == VIOLET and n >= 120 for k, n in slices(seq)) == count, phase
    print("PASS all 40 PWM frame alignments")

    scene(b, percent=5, fn=1)
    assert slices(tick(b) for _ in range(2000)) == [(RED, 500), (DARK, 500)] * 2
    wr(b, 0x3AEF, 6)
    assert tick(b) == "4d0000" and state(b) == (1, 0)
    wr(b, 0x3AD0, 0)
    assert tick(b) == DARK
    wr(b, 0x3AEF, 5)
    assert tick(b) == RED and state(b) == (2, 999)
    print("PASS critical threshold crossing and no queued flash")

    for params in (dict(radio=1), dict(radio=2), dict(vbus=1), dict(dpi=1), dict(flash=1)):
        for p in (5, 97):
            scene(a, percent=p, **params)
            scene(b, percent=p, **params)
            length = 3010 if params.get("dpi") else 530 if params.get("flash") else 1300
            limit = 3000 if params.get("dpi") else 249 if params.get("flash") else length
            for i in range(length):
                if i == 12:
                    for vm in (a, b):
                        wr(vm, 0x3AD0, 1)
                ca, cb = tick(a), tick(b)
                if i < limit:
                    assert ca == cb, (i, ca, cb, params)
    scene(b, percent=97, vbus=1, fn=1)
    for _ in range(40):
        tick(b)
    wr(b, 0x3205, 0)
    assert slices(tick(b) for _ in range(700)) == (
        [(DARK, 128), (VIOLET, 128)] * 2 + [(DARK, 128), ("0300f6", 60)])
    scene(b, percent=50, dpi=1)
    for _ in range(20):
        tick(b)
    wr(b, 0x3AD0, 1)
    assert slices(tick(b) for _ in range(3200)) == [
        ("784512", 2979), (DARK, 1), ("370069", 220)]
    print("PASS OEM display priorities, virtual USB removal and Fn during DPI")
