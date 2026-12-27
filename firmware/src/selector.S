/* R5 Ultra 840 HS1 | ARMv7E-M Thumb | optional one-profile Fn latch.
 * For the byte-verified 00.00.12.00 application. HS2 retains this selector.
 * r4 key index, r5 event, r6 layer selected by original held-key logic.
 * [sp,sp+4] are the original payload buffer. The original call at +50
 * and its pop at +54 stay intact. No additional stack or state.
 */
.syntax unified
.cpu cortex-m4
.thumb
.text
.balign 4
.globl hs1_selector
.thumb_func
hs1_selector:
    rsb.w   r0,r4,r4,lsl #4     /* 15-byte record */
    ldr     r1,[pc,#80]         /* existing active map literal */
    add     r0,r1
    ldrb    r1,[r0,#1]          /* main function type */
    cmp     r1,#9
    bne     normal
    ldrb    r1,[r0,#8]          /* explicit secondary assignment off */
    cbnz    r1,normal
    cmp     r5,#1
    bne     done                /* only a press can change the layer */
    eors    r5,r6               /* press: active -> release, inactive -> press */
    b       dispatch            /* base Fn both ways; original handler sets Fn */
normal:
    rsb.w   r1,r6,r6,lsl #3     /* 7 bytes per layer */
    add     r0,r1
dispatch:
    ldr.w   r1,[r0,#3]
    ldrb    r2,[r0,#7]
    mov     r3,sp
    str     r1,[r3]
    strb    r2,[r3,#4]
    ldrb    r0,[r0,#1]
    mov     r2,r4
    mov     r1,r5
call_site:
    .space 4                    /* placeholder, original instruction retained */
done:
