"""Check all battery levels, Fn pulses and PWM values."""
import struct
from unicorn import Uc,UC_ARCH_ARM,UC_MODE_THUMB,UC_MODE_MCLASS,UC_PROT_READ,UC_PROT_WRITE,UC_PROT_EXEC,UC_HOOK_MEM_WRITE
from unicorn.arm_const import *
from itertools import product

BASE = 0x27000


def run_tests(app):
    u=Uc(UC_ARCH_ARM,UC_MODE_THUMB|UC_MODE_MCLASS)
    u.ctl_set_cpu_model(UC_CPU_ARM_CORTEX_M4)
    u.mem_map(BASE,0x23000,UC_PROT_READ|UC_PROT_EXEC)
    u.mem_write(BASE,app)
    u.mem_map(0x20000000,65536,UC_PROT_READ|UC_PROT_WRITE)
    SP=0x2000ff00
    P,FN,PH,T,RGB=0x20003aef,0x20003ad0,0x20003d07,0x20003232,0x20003d08
    expected={(T,2),(PH,1),(RGB,1),(RGB+1,1),(RGB+2,1)}
    written=set()
    def watch(uc,ty,a,n,v,d):
        assert (a,n) in expected,(hex(a),n,v)
        written.add((a,n))
    h=u.hook_add(UC_HOOK_MEM_WRITE,watch)
    def put(a,v):u.mem_write(a,bytes([v]))
    def run(a,e):
        u.reg_write(UC_ARM_REG_SP,SP);u.reg_write(UC_ARM_REG_LR,0x27001)
        u.emu_start(a|1,e,count=100)
        assert u.reg_read(UC_ARM_REG_PC)==e and u.reg_read(UC_ARM_REG_SP)==SP and u.reg_read(UC_ARM_REG_LR)==0x27001
    def begin(m=0,t=0):
        put(PH,m);u.mem_write(T,struct.pack('<H',t))
    def sample(p,fn=0):
        put(P,p);put(FN,fn)
        run(0x350e2,0x35152)
        return tuple(u.mem_read(RGB,3))
    def state():
        return u.mem_read(PH,1)[0],struct.unpack('<H',bytes(u.mem_read(T,2)))[0]
    def color(p):
        if p>100:return (0,0,0)
        if p<=5:return (255,0,0)
        # Separate reference in real-number notation including nearest-integer rounding.
        total=round(77+(255-77)*(p-6)/94)
        red=min(total,round(94*(100-p)/85))
        return red,0,total-red
    regs=[globals()['UC_ARM_REG_R'+str(i)] for i in range(4,13)]
    for i,r in enumerate(regs):u.reg_write(r,0x12345670+i)
    n=0
    for p,fn,m,t in product(range(256),range(2),range(3),(0,1,127,128,129,255,256,257,383,384,499,500,501,512,639,640,999)):
        begin(m,t)
        if p<=5:
            remain=t if t and m==2 else 1000
            expect=(255 if remain>500 else 0,0,0)
            advance=(2,remain-1)
        else:
            remain=0 if m==2 else t if m==fn else 384+256*fn
            expect=color(p) if not remain else ((255,0,255) if (remain-1)&128 else (0,0,0))
            advance=(fn,max(remain-1,0))
        c=sample(p,fn)
        assert c==expect and state()==advance,(p,fn,m,t,c,expect,state(),advance)
        n+=1
    assert written==expected and all(u.reg_read(r)==0x12345670+i for i,r in enumerate(regs))
    print('PASS',n,'ARM states. Only original RGB, phase, timer written. Preserved SP, LR, R4-R12.')
    for p in (6,15,16,50,79,95,100):
        begin()
        assert sample(p)==color(p)
        for f,d in [(1,640),(0,384)]:
            series=[sample(p,f) for _ in range(d+50)]
            assert series[d:]==[color(p)]*50
            count=sum(c==(255,0,255) and series[k-1]!=(255,0,255) for k,c in enumerate(series[:d]))
            assert count==f+1
    begin()
    for tick in range(3000):
        assert sample(5,(tick//187)%2)==((255,0,0) if tick%1000<500 else (0,0,0)),tick
    assert sample(6,1)==color(6)
    print('PASS activation 2 / deactivation 1, restore, critical warning preempts both directions, release at 6%.')
    u.hook_del(h)
    def pwm():
        put(0x20003d00,20);put(0x20003d5a,0);u.reg_write(UC_ARM_REG_R4,0)
        run(0x353e0,0x3545e);u.reg_write(UC_ARM_REG_R0,0);run(0x2f2d0,0x2f2f6)
        return tuple(v&0x7fff for v in struct.unpack('<3H',u.mem_read(0x20003ce0,6)))
    for p in range(100,-1,-1):
        begin(); v=sample(p)
        assert color(p)==v==pwm(),(p,v,pwm())
    print('PASS all 101 levels in original ARM PWM converter.')
