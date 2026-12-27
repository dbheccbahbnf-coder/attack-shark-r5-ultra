"""Exercise the HS1 selector as included in HS2, with synthetic mappings."""
import itertools
from unicorn import Uc, UC_ARCH_ARM, UC_MODE_THUMB, UC_MODE_MCLASS, UC_PROT_READ, UC_PROT_EXEC, UC_PROT_WRITE, UC_HOOK_MEM_WRITE
from unicorn.arm_const import UC_ARM_REG_R0 as R0, UC_ARM_REG_R1 as R1, UC_ARM_REG_R2 as R2, UC_ARM_REG_R3 as R3, UC_ARM_REG_R7 as R7, UC_ARM_REG_SP as SP, UC_ARM_REG_PC as PC, UC_ARM_REG_LR as LR

BASE=0x27000
MAP=0x2000486c
FN=0x20003ad0
PROFILE=0x20004544
POLL_INDEX=0x20003aa4
HOLD=0x20003ae8
indices={'left':1,'right':2,'middle':3,'back':4,'forward':5,'dpi':20,'wheelUp':16,'wheelDown':17}
keys=list(indices)
switches=['middle','back','forward','dpi']
def require(ok,why):
    if not ok: raise RuntimeError(why)
def pos(key,layer):return MAP+15*keys.index(key)+1+layer*7
def mk(data):
    require(2<=len(data)<=7 and data[1]==len(data)-2,'Malformed binding')
    return data.ljust(7,b'\0')
def ordinary(k):return { 'dpi':b'\x07\x01\x06' }.get(k,bytes([1,1,indices[k]]))
fn=b'\x09\0'
off=b'\0\0'
def U(data,profile):
    m=Uc(UC_ARCH_ARM,UC_MODE_THUMB|UC_MODE_MCLASS)
    m.mem_map(BASE,0x23000,UC_PROT_READ|UC_PROT_EXEC)
    m.mem_write(BASE,data)
    m.mem_map(0x20000000,0x10000,UC_PROT_READ|UC_PROT_WRITE)
    m.mem_write(PROFILE,bytes([profile-1,3]))
    for k in keys:
        m.mem_write(pos(k,0)-1,bytes([indices[k]])+mk(ordinary(k))+mk(ordinary(k)))
    return m
def flag(m):return m.mem_read(FN,1)[0]
def route(m,k,ev,consume=False):
    # Execute the real press/release tracker. Model only a normal, already paired
    # input device. The radio callbacks are outside this model.
    sp=0x2000ff00
    m.reg_write(SP,sp);m.reg_write(LR,BASE|1)
    m.reg_write(R0,ev);m.reg_write(R1,keys.index(k))
    m.emu_start(0x3c1e9,0x3c27e,count=140)
    require(m.reg_read(PC)==0x3c27e,'tracking')
    if consume:m.reg_write(R7,1)
    m.emu_start(0x3c2e7,0x3c31a,count=140)
    pc=m.reg_read(PC)
    if pc==BASE:
        require(m.reg_read(SP)==sp,'stack return')
        return None
    require(pc==0x3c31a and m.reg_read(R3)==sp-32,'dispatch')
    packet=(m.reg_read(R0),m.reg_read(R1),m.reg_read(R2),bytes(m.mem_read(m.reg_read(R3),5)))
    if packet[0]==9:
        # Execute the actual Fn handler and both returns, not a Python toggle.
        m.emu_start(0x3c31b,BASE,count=300)
    else:
        # Stop at the consumer for macros, mouse buttons and user actions.
        m.emu_start(0x3c31f,BASE,count=5)
    require(m.reg_read(PC)==BASE and m.reg_read(SP)==sp,'return')
    return packet
def expect(m,k,down,binding):
    actual=route(m,k,down)
    expected=(binding[0],down,keys.index(k),mk(binding)[2:])
    require(actual==expected,('binding',k,actual,expected))
def assign(m,p,k,n,b):
    # Exercise the existing application parser on virtual memory. Stop before
    # any save/notification callback. Read back through the normal getter.
    slot=0x200045ce+(p-1)*0x10c
    m.mem_write(slot,bytes(m.mem_read(MAP,120)))
    expected=bytearray(m.mem_read(MAP,120))
    i=pos(k,n)-MAP
    expected[i:i+7]=mk(b)
    mailbox=0x2000634f
    for cmd in [bytes([3+len(b),3,0,p,indices[k],n])+b, bytes([15,3,128,p,indices[k],n,255,10])]:
        m.mem_write(mailbox,(bytes([0,0,0,2])+cmd).ljust(65,b'\0'))
        m.reg_write(SP,0x2000ff00);m.reg_write(LR,BASE|1);m.reg_write(R0,0)
        end=0x3c3ea if cmd[2]==0 else 0x3c488
        m.emu_start(0x3c345,end,count=1600)
        require(m.reg_read(PC)==end,'parser')
    require(m.mem_read(mailbox+10,len(b))==b,('readback',b))
    require(m.mem_read(MAP,120)==expected and m.mem_read(slot,120)==expected,'mapping mismatch')
def setup(code,p,k,toggle):
    m=U(code,p)
    if toggle:assign(m,p,k,1,off)
    assign(m,p,k,0,fn)
    return m
def changed(m):
    return bytes(m.mem_read(PROFILE,2)),bytes(m.mem_read(MAP,120)),bytes(m.mem_read(POLL_INDEX,1))
def exercise(old,new):
    tests=pairs=ordinary_count=0
    for p,k in itertools.product((1,2,3),switches):
        for binary,toggle in [(old,True),(old,False),(new,False)]:
            m=setup(binary,p,k,toggle)
            for down in (1,0):
                expect(m,k,down,fn)
                require(flag(m)==down,'stock hold')
        m=setup(new,p,k,True)
        other='forward' if k!='forward' else 'back'
        witness='wheelUp'
        base=ordinary(other)
        alt=bytes([17,2,0,2 if other=='forward' else 3])
        assign(m,p,other,1,alt)
        assign(m,p,witness,1,b'\x05\x02\0\xe9')
        original=changed(m)
        writes=[]
        def track(m,a,addr,size,value,ud):
            if addr<0x2000fe00 and addr not in (FN,HOLD,HOLD+2):
                writes.append((addr,size))
        m.hook_add(UC_HOOK_MEM_WRITE,track)
        for j in range(12):
            state=j%2
            # Consecutive clicks including a held ordinary key across release.
            require(flag(m)==state,'initial latch')
            expect(m,other,1,alt if state else base)
            event=route(m,k,1)
            require(event[:3]==(9,1-state,keys.index(k)) and flag(m)==1-state,'tap action')
            require(route(m,k,0) is None and flag(m)==1-state,'tap must persist')
            expect(m,other,0,alt if state else base)
            for down in [1,0]:
                expect(m,other,down,base if state else alt)
                expect(m,witness,down,ordinary(witness) if state else b'\x05\x02\0\xe9')
            require(original==changed(m),'profile or mappings changed')
            require(not writes,('unrelated state update',writes[:2]))
            require(m.mem_read(HOLD,4)==bytes(4),'unreleased key')
            tests+=1
        require(flag(m)==0,'return to primary')
        for d in [1,0]:
            require(route(m,k,d,True)==None and flag(m)==0,'consumed key')
        pairs+=1
    # DEFAULT and HS1 must deliver the same complete action, index and payload
    # on all other assignments, including press/release spanning layer changes.
    x,y=U(old,1),U(new,1)
    for k in keys:
        for i in [0,1]:
            for code in (0,1,2,5,7,8,10,13,16,17,18):
                payload=bytes([code,5,keys.index(k),i,0x78,0x90,0xab])
                for m in (x,y):
                    m.mem_write(pos(k,i),payload)
                    m.mem_write(FN,bytes([i]))
                for ev in (1,0):
                    if ev==0:
                        for m in (x,y):m.mem_write(FN,bytes([1-i]))
                    require(route(x,k,ev)==route(y,k,ev),'dispatch regression')
                    ordinary_count+=1
    # Exercise a single profile containing BOTH side macro IDs as well as
    # normal direction buttons. No reset or snapshot reload in between taps.
    for p,switch,invert in itertools.product((1,2,3),['middle','dpi'],[False,True]):
        m=setup(new,p,switch,True)
        for k,slot in [('forward',2),('back',3)]:
            assign(m,p,k,int(not invert),bytes([17,2,0,slot]))
        initial=changed(m)
        for layer in (0,1,0,1,0):
            if flag(m)!=layer:
                require(route(m,switch,1)[:2]==(9,layer),'Fn command')
                require(route(m,switch,0)==None,'release routed unexpectedly')
            for k,slot in [('forward',2),('back',3)]:
                binding=bytes([17,2,0,slot]) if bool(layer)!=invert else ordinary(k)
                for down in (1,0):expect(m,k,down,binding)
            require(flag(m)==layer and initial==changed(m),'single-profile routing')
        assign(m,p,switch,1,ordinary(switch))
        for down in (1,0):
            expect(m,switch,down,fn)
            require(flag(m)==down,'hold mode after removing HS1 marker')
    print('PASS simultaneous forward/back assignments on either layer in 12 configurations. Hold mode restored after marker removal.')
    print(f'PASS {pairs} profile/button combinations, {tests} taps and releases, including held-key transfers and macro/scroll selection.')
    print(f'PASS {ordinary_count} other events matched the original application at dispatch including all 5 payload bytes.')
    print('PASS hold controls, layer releases, consumed events, original profile index, polling-rate sentinel, binding maps and write scope.')
