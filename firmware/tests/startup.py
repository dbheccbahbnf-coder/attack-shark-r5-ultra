"""Compare both startup LED routines in synthetic RAM."""
import hashlib
import itertools
from collections import Counter
import struct

from unicorn import (Uc, UC_ARCH_ARM, UC_MODE_MCLASS, UC_MODE_THUMB, UC_PROT_READ,
                     UC_PROT_WRITE, UC_PROT_EXEC, UC_HOOK_CODE, UC_HOOK_MEM_WRITE)
import unicorn.arm_const as arm

BASE = 0x27000
ORIGINAL = "26f4499f5bb7b3de77539be59f5a5cc900bc5f93df7ada1894066de1ea617540"
ENTRY, ACTIVE, SKIP = 0x34FC8, 0x34F8A, 0x3508E
RAM, SIZE, SP = 0x20000000, 0x10000, 0x2000FF00
MODE, FLAG, AGE, TICKS, PHASES, RGB = 0x3204, 0x3D01, 0x3D02, 0x3D04, 0x3D06, 0x3D08
MODES = (0, 1, 2, 3, 255)
FLAGS = (0, 1, 2, 255)
AGES = (0, 1, 2, 3, 4, 127, 254, 255)
COUNTS = (0, 1, 997, 998, 999, 1000, 1001, 32767, 32768, 65534, 65535)
PHASE_VALUES = ((0,0), (0,1), (1,0), (1,1), (2,255), (255,2))
REGS = [getattr(arm, 'UC_ARM_REG_R'+str(i)) for i in range(13)]
PC, RSP, LR = arm.UC_ARM_REG_PC, arm.UC_ARM_REG_SP, arm.UC_ARM_REG_LR


def require(good, reason):
    if not good:
        raise AssertionError(reason)


def seed(case, idx):
    mode, enabled, age, ticks, phases = case
    # Nonzero canaries around the fields, different initial values for the RGB
    # channels. Pairs cover both real phases and non-boolean flag values.
    buf = bytearray(bytes((idx % 256, (idx ^ 0x5a) % 256, 0x71, 0xcc)) * (SIZE//4))
    buf[MODE], buf[FLAG], buf[AGE] = mode, enabled, age
    struct.pack_into('<H', buf, TICKS, ticks)
    buf[PHASES:PHASES+2] = bytes(phases)
    buf[RGB:RGB+3] = bytes((0x8d, 0xa2, 0x4c))
    return bytes(buf)


def reference(buf):
    # Independent reference, checking wrap before comparison. The first
    # counter is 16 bits and the second is 8 bits on the OEM application.
    if not buf[FLAG]:
        return SKIP, buf
    out = bytearray(buf)
    ticks = (struct.unpack_from('<H', buf, TICKS)[0] + 1) & 0xffff
    if ticks >= 1000:
        ticks = 0
        out[AGE] = (buf[AGE] + 1) & 0xff
    struct.pack_into('<H', out, TICKS, ticks)
    out[RGB:RGB+3] = bytes({1:(255,0,0), 2:(0,0,255)}.get(buf[MODE], (0,0,0)))
    if out[AGE] >= (1 if buf[MODE] == 2 else 3):
        out[FLAG] = out[AGE] = 0
        out[PHASES:RGB+3] = bytes(5)
    return ACTIVE, bytes(out)


class Machine:
    def __init__(self, data):
        u = self.vm = Uc(UC_ARCH_ARM, UC_MODE_THUMB | UC_MODE_MCLASS)
        u.ctl_set_cpu_model(arm.UC_CPU_ARM_CORTEX_M4)
        u.mem_map(BASE, (len(data)+4095) & ~4095, UC_PROT_READ | UC_PROT_EXEC)
        u.mem_write(BASE, data)
        u.mem_map(RAM, SIZE, UC_PROT_READ | UC_PROT_WRITE)
        self.stack_floor = SP
        self.writes = set()
        # The exit instruction itself must never run. Use the same hooks for
        # both candidate and reference, with a second instruction-count bound.
        for endpoint in (ACTIVE, SKIP):
            u.hook_add(UC_HOOK_CODE, self.stop, begin=endpoint, end=endpoint)
        u.hook_add(UC_HOOK_MEM_WRITE, self.track_write)
        self.track_sp = False

    def stop(self, u, address, size, data):
        self.stopped = address
        u.emu_stop()

    def stack(self, u, address, size, data):
        self.stack_floor = min(self.stack_floor, u.reg_read(RSP))

    def track_write(self, u, kind, address, size, value, data):
        self.writes.update(range(address, address+size))

    def run(self, buf, idx):
        u = self.vm
        u.mem_write(RAM, buf)
        values = [(0xa1259903 + i*0x10371ae9 + idx*131) & 0xffffffff for i in range(13)]
        for reg, value in zip(REGS, values):
            u.reg_write(reg, value)
        u.reg_write(RSP, SP)
        u.reg_write(LR, BASE | 1)
        u.reg_write(arm.UC_ARM_REG_APSR, (idx & 15) << 28)
        self.stopped = None
        self.stack_floor = SP
        self.writes.clear()
        u.emu_start(ENTRY | 1, 0, count=300)
        require(self.stopped in (ACTIVE, SKIP) and u.reg_read(PC) == self.stopped, "Unexpected exit or instruction bound")
        require(u.reg_read(RSP) == SP, "Unbalanced SP")
        for i in range(4,12):
            require(u.reg_read(REGS[i]) == values[i], f"R{i} clobbered")
        # A PUSH/POP may leave unused bytes below SP. Only mask bytes the
        # routine actually reserved on its stack. Never mask live stack data.
        if not self.track_sp and any(SP-256 <= a < SP for a in self.writes):
            self.track_sp = True
            u.hook_add(UC_HOOK_CODE, self.stack)
            u.ctl_flush_tb()
            return self.run(buf, idx)
        require(SP-256 <= self.stack_floor <= SP, "Unexpected stack depth")
        allowed = {RAM + i for i in (FLAG, AGE, TICKS, TICKS+1, PHASES, PHASES+1, RGB, RGB+1, RGB+2)}
        scratch = set(range(self.stack_floor, SP))
        require(self.writes <= allowed | scratch, f"Extra RAM writes: {self.writes - allowed - scratch}")
        final = u.mem_read(RAM, SIZE)
        if scratch:
            final[self.stack_floor-RAM:SP-RAM] = buf[self.stack_floor-RAM:SP-RAM]
        return self.stopped, bytes(final), self.writes - scratch, len(scratch)


def compare(old, new):
    require(hashlib.sha256(old).hexdigest() == ORIGINAL, "First image must be OEM R5 Ultra 840 v0.00.12.00")
    print("R5 840 startup RGB. Identical images (test harness self-check):", old == new)
    print("Candidate application SHA-256:", hashlib.sha256(new).hexdigest())
    a, b = Machine(old), Machine(new)
    exits = Counter()
    stack = [0,0]
    for idx, case in enumerate(itertools.product(MODES, FLAGS, AGES, COUNTS, PHASE_VALUES)):
        try:
            buf = seed(case, idx)
            end, expected = reference(buf)
            left, right = a.run(buf, idx), b.run(buf, idx)
            require(left[0] == end == right[0], f"Exit mismatch: {left[0]}, {right[0]}, expected {end}")
            for j, state in enumerate((left,right)):
                if state[1] != expected:
                    k = next(i for i, (x, y) in enumerate(zip(state[1], expected)) if x != y)
                    raise AssertionError(f"Image {j}: RAM offset {k:#x}, got {state[1][k]}, expected {expected[k]}")
                stack[j] = max(stack[j], state[3])
            # Equivalent final state matters. Coalesced byte stores, for
            # example, must not introduce writes to adjacent control fields.
            require(right[2] <= left[2], f"Unexpected state writes by candidate: {right[2]-left[2]}")
            exits[end] += 1
        except Exception as exc:
            raise RuntimeError(f"Case {idx}: mode,flag,age,ticks,phases = {case}: {exc}") from exc
    require(all(exits[e] for e in (ACTIVE,SKIP)), "Missing branch coverage")
    print(f"PASS {sum(exits.values())} pairs. Active exits {exits[ACTIVE]}, skipped {exits[SKIP]}.")
    print("Both images match expected live RAM and exit PC. SP and R4-R11 preserved.")
    print("Maximum released scratch stack bytes (OEM, candidate):", *stack)
    print("Only the startup LED routine ran. No device, physical observation or persistence test.")
