using System;
using System.Collections.Generic;
using System.Linq;

// Synthetic in-memory device for R5Check.Tests only. No HID calls or input events.
internal sealed class BankMock : MouseHardware.ILink
{
    public bool Wired { get; set; }
    internal byte Profile = 1;
    internal readonly byte[] MouseVersion = { 0, 0, 12, 0 };
    internal int UnknownSlot = -1;
    internal int LinkReads, ReadCount;
    internal readonly Dictionary<int, byte[]> FnButtons = new Dictionary<int, byte[]>();
    internal readonly Dictionary<int, byte[]> Slots = new Dictionary<int, byte[]>();

    internal BankMock()
    {
        // Generated wheel/delay records exercise both single and multi-chunk reads.
        // These are invented fixtures. No exported user data enters the test.
        for (int i = 1; i <= 3; i++)
            Slots[i] = Enumerable.Repeat(new byte[] { 0x10, 1, 0x20, (byte)(10 + i) }, i == 1 ? 14 : 1)
                .SelectMany(a => a).ToArray();
    }

    public byte[] Exchange(byte[] q)
    {
        if (q == null || q.Length != 65 || q[0] != 0 || q[1] != 0 || q[2] != 0 || q[6] < 128)
            throw new Exception("Invalid report or write attempted against the read-only fixture.");
        int op = (q[5] << 8) | q[6];
        if (q[3] != 2 && !(q[3] == 0 && !Wired && (op == 0x81 || op == 0x284)))
            throw new Exception("Unexpected destination.");
        ReadCount++;
        byte[] r = (byte[])q.Clone();
        r[1] = 0xA1;
        int id = (q[7] << 8) | q[8];
        switch (op)
        {
            case 0x081: MouseVersion.CopyTo(r, 7); break;
            case 0x083: r[8] = 74; break;
            case 0x085: r[7] = Profile; break;
            case 0x087: r[9] = 180; break;
            case 0x088: r[8] = 4; break;
            case 0x180: case 0x182: case 0x188: case 0x189: case 0x284: r[8] = 1; break;
            case 0x184: case 0x18A: case 0x18F: break;
            case 0x181:
                // One DPI stage in each profile, identical values on X and Y.
                new byte[] { 1, 3, 32, 3, 32 }.CopyTo(r, 8);
                break;
            case 0x281:
                for (int i = 8; i < 26; i++) r[i] = (byte)(q[7] + i);
                break;
            case 0x380:
                LinkReads++;
                if (q[9] == 1 && FnButtons.TryGetValue(id, out var custom))
                    custom.CopyTo(r, 10);
                else if (q[8] == 20) new byte[] { 7, 1, 6 }.CopyTo(r, 10);
                else if (q[8] == 5 && q[9] == 0) new byte[] { 16, 3, 0, q[7], 1 }.CopyTo(r, 10);
                else new byte[] { 1, 1, q[8] }.CopyTo(r, 10);
                break;
            case 0x481:
                if (id == UnknownSlot) r[1] = 0xA3;
                else if (!Slots.ContainsKey(id)) r[1] = 0xA2;
                else r[12] = checked((byte)Slots[id].Length);
                break;
            case 0x483:
                int offset = (q[9] << 24) | (q[10] << 16) | (q[11] << 8) | q[12];
                Buffer.BlockCopy(Slots[id], offset, r, 14, q[13]);
                break;
            default: throw new Exception("Unexpected operation in the read-only fixture.");
        }
        return r;
    }

    public void Dispose() { }
}
