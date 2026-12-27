/* R5 Ultra 840 HS2. Physical LED only. No command handler, I/O or NVM.
 * The state byte at RGB-1 and aligned timer halfword are the old blink
 * phase and timer. 0=base, 1=Fn, 2=critical. Logical ticks at 1 kHz.
 * The battery and existing Fn bit are read only. R0-R3 scratch as OEM.
 * Original startup light compacted by the prior R5 5.3 experiment.
 */
.syntax unified
.cpu cortex-m4
.thumb
.section .text,"ax",%progbits
.balign 4
.Lbase:
    ldr r0, .Lboot
    ldrb r1, [r0]
    cmp r1, #0
    beq.w .Lstandard
    ldr r2, .LbootTicks
    ldrh r1, [r2]
    adds r1, #1
    uxth r1, r1
    strh r1, [r2]
    cmp.w r1, #1000
    blo .Lmode
    movs r1, #0
    strh r1, [r2]
    ldrb r1, [r0,#1]
    adds r1, #1
    strb r1, [r0,#1]
.Lmode:
    ldr r3, .Lrgb
    movs r2, #0
    strb r2, [r3]
    strb r2, [r3,#1]
    strb r2, [r3,#2]
    ldr r1, .Lpowered
    ldrb r1, [r1,#-1]
    cmp r1, #2
    bne .Lother
    movs r2, #255
    strb r2, [r3,#2]
    ldrb r1, [r0,#1]
    cmp r1, #1
    blo .Lexit
    b .Lfinished
.Lother:
    cmp r1, #1
    bne .Lwait
    movs r2, #255
    strb r2, [r3]
.Lwait:
    ldrb r1, [r0,#1]
    cmp r1, #3
    blo .Lexit
.Lfinished:
    movs r1, #0
    strb r1, [r0]
    strb r1, [r0,#1]
    strb r1, [r0,#5]
    strb r1, [r0,#6]
    strb r1, [r3]
    strb r1, [r3,#1]
    strb r1, [r3,#2]
    b .Lexit

    .org 0x35030-0x34fc8,0
.Lcharge:
    /* HS2 Fade. Steady battery indication, p = 6..100.
     * Total LED PWM is 77..255. Red is a fraction of the discharge
     * down to 15%, then takes the entire remaining PWM allocation.
     * Everything outside this block stays identical to HS2. */
    ldr r0, .LlowFlag
    ldrb r0, [r0,#-22]
    movs r2,#0
    movs r1,#0
    cmp r0,#100
    bhi .Lemit
    subs r0,#6
    blo .Lemit
    movs r2,#178
    muls r2,r0,r2
    adds r2,#47
    movs r1,#94
    udiv r2,r2,r1
    adds r2,#77
    rsb.w r0,r0,#94
    muls r1,r0,r1
    adds r1,#42
    movs r0,#85
    udiv r1,r1,r0
    cmp r1,r2
    it hi
    movhi r1,r2
    subs r2,r2,r1
    b .Lemit

    .org 0x3507c-0x34fc8,0
.Lemit:
    movs r0,#0
    strb r1,[r3]
    strb r0,[r3,#1]
    strb r2,[r3,#2]
    b .Lnext
    .org 0x3508c-0x34fc8,0
.Lexit:
    .org 0x3508e-0x34fc8,0
.Lstandard:
    .org 0x350e4-0x34fc8,0
    /* r0 = &low flag on entry. Its value and the ADC stay untouched. */
    ldr r3,.Lrgb
    ldr r2,.Lticks
    ldrb r1,[r0,#-22]
    cmp r1,#5
    bls .Llow
    ldrb r0,[r0,#-53]
    ldrb r1,[r3,#-1]
    strb r0,[r3,#-1]
    cmp r0,r1
    beq .Lsame
    cmp r1,#2
    bhs .Lcancel
    /* low bit 7 alternates dark and full violet every 128 ticks.
       640 ticks: off/on/off/on/off. 384 ticks: off/on/off. */
    lsls r0,r0,#8
    add.w r0,r0,#384
    b .Lfn
.Lcancel:
    movs r0,#0
    strh r0,[r2]
    b .Lcharge
.Lsame:
    ldrh r0,[r2]
    cmp r0,#0
    beq .Lcharge
.Lfn:
    subs r0,#1
    strh r0,[r2]
    lsls r0,r0,#24
    asrs r1,r0,#31
    mov r2,r1
    b .Lemit
.Llow:
    ldrb r0,[r3,#-1]
    movs r1,#2
    strb r1,[r3,#-1]
    cmp r0,#2
    bne .Lrestart
    ldrh r0,[r2]
    cbnz r0,.Lcount
.Lrestart:
    mov.w r0,#1000
.Lcount:
    subs r0,#1
    strh r0,[r2]
    movs r1,#0
    movs r2,#0
    cmp.w r0,#500
    it hs
    movhs r1,#255
    b .Lemit
    .org 0x35152-0x34fc8,0
.Lnext:
    .org 0x35388-0x34fc8,0
.Lrgb: .word 0x20003d08
.Lboot: .word 0x20003d01
.LbootTicks: .word 0x20003d04
    .org 0x3539c-0x34fc8,0
.Lphase: .word 0x20003d07
.Lpowered: .word 0x20003205
    .org 0x353ac-0x34fc8,0
.LlowFlag: .word 0x20003b05
    .org 0x353b0-0x34fc8,0
.Lticks: .word 0x20003232
