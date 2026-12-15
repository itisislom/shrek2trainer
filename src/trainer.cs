using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Collections.Generic;

public class CharacterDef
{
    public string ClassName;
    public string NameEN;
    public string NameRU;
    public string Category;
    public string Label;
    public bool IsHero;
    public bool NeedsLabelSet;
    public bool IsFlying;
    public bool NeedsController;

    public CharacterDef(string cls, string en, string ru, string cat, string lbl, bool hero, bool needsLbl, bool flying, bool needsCtrl)
    {
        ClassName = cls;
        NameEN = en;
        NameRU = ru;
        Category = cat;
        Label = lbl;
        IsHero = hero;
        NeedsLabelSet = needsLbl;
        IsFlying = flying;
        NeedsController = needsCtrl;
    }
}

public class ShrekMemory : IDisposable
{
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int read);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int written);
    [DllImport("psapi.dll", SetLastError = true)]
    static extern bool EnumProcessModules(IntPtr h, [Out] IntPtr[] mods, uint cb, out uint needed);
    [DllImport("psapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetModuleBaseName(IntPtr h, IntPtr mod, StringBuilder name, uint size);

    const uint PROCESS_ACCESS = 0x0010 | 0x0020 | 0x0008 | 0x0400;
    const uint RVA_GOBJOBJECTS = 0x001CB83C;
    const uint RVA_GNAMES = 0x001C4150;
    const int OFF_UOBJ_OUTER = 0x18;
    const int OFF_UOBJ_NAME = 0x20;
    const int OFF_UOBJ_CLASS = 0x24;
    const int OFF_UPROP_OFFSET = 0x4C;
    const int OFF_UBOOL_BITMASK = 0x70;
    const int OFF_UCLASS_DEFAULTS_DATA = 0x4EC;
    const int OFF_UCLASS_DEFAULTS_NUM = 0x4F0;
    const int OFF_UINPUT_BINDINGS = 0x2B0;
    const int OFF_UINPUT_VIEWPORT = 0xEA4;
    const int KEY_F22 = 0x85;

    readonly object syncLock = new object();
    IntPtr hProc = IntPtr.Zero;
    int attachedPid;
    uint coreBase;
    uint uInputPtr;
    uint uViewportPtr;
    int lastResolveTick;

    int offPlayerActor = -1;
    int offCtrlPawn = -1;
    int offCtrlGod = -1;
    uint maskCtrlGod;
    int offActorPhysics = 0x41;
    int offActorCollideWorld = -1;
    uint maskActorCollideWorld;
    int offActorCollideWhenPlacing = -1;
    uint maskActorCollideWhenPlacing;
    int offActorCollideActors = -1;
    uint maskActorCollideActors;
    int offActorBlockActors = -1;
    uint maskActorBlockActors;
    int offActorBlockPlayers = -1;
    uint maskActorBlockPlayers;
    int offActorLocation = -1;
    int offActorRotation = -1;
    int offActorVelocity = -1;
    int offActorColHeight = -1;
    int offActorColRadius = -1;
    int offActorBase = -1;
    int offPawnHealth = -1;
    int offKwMaxHealth = -1;
    int offKwTakesDamage = -1;
    uint maskKwTakesDamage;
    int offKwTakesDamageCheat = -1;
    uint maskKwTakesDamageCheat;
    int offKwCanBlink = -1;
    uint maskKwCanBlink;
    int offHeroInvuln = -1;
    uint maskHeroInvuln;

    Dictionary<int, string> nameCache = new Dictionary<int, string>();
    Dictionary<uint, string> objNameCache = new Dictionary<uint, string>();

    public bool IsSynced
    {
        get
        {
            lock (syncLock)
            {
                return hProc != IntPtr.Zero && uViewportPtr != 0 && offPlayerActor >= 0 && offCtrlPawn >= 0 && offCtrlGod >= 0 && offActorCollideWorld >= 0;
            }
        }
    }

    public bool HasDynamicExec
    {
        get
        {
            lock (syncLock)
            {
                if (hProc == IntPtr.Zero || uInputPtr == 0) return false;
                uint fstrAddr = uInputPtr + (uint)(OFF_UINPUT_BINDINGS + KEY_F22 * 12);
                uint dataPtr = ReadUInt32(fstrAddr);
                int arrMax = ReadInt32(fstrAddr + 8);
                return dataPtr > 0x10000 && arrMax >= 96;
            }
        }
    }

    public void Detach()
    {
        lock (syncLock)
        {
            if (hProc != IntPtr.Zero)
            {
                CloseHandle(hProc);
                hProc = IntPtr.Zero;
            }
            attachedPid = 0;
            coreBase = 0;
            uInputPtr = 0;
            uViewportPtr = 0;
            offPlayerActor = -1;
            offCtrlPawn = -1;
            offCtrlGod = -1;
            maskCtrlGod = 0;
            offActorPhysics = 0x41;
            offActorCollideWorld = -1;
            maskActorCollideWorld = 0;
            offActorCollideWhenPlacing = -1;
            maskActorCollideWhenPlacing = 0;
            offActorCollideActors = -1;
            maskActorCollideActors = 0;
            offActorBlockActors = -1;
            maskActorBlockActors = 0;
            offActorBlockPlayers = -1;
            maskActorBlockPlayers = 0;
            offActorLocation = -1;
            offActorRotation = -1;
            offActorVelocity = -1;
            offActorColHeight = -1;
            offActorColRadius = -1;
            offActorBase = -1;
            offPawnHealth = -1;
            offKwMaxHealth = -1;
            offKwTakesDamage = -1;
            maskKwTakesDamage = 0;
            offKwTakesDamageCheat = -1;
            maskKwTakesDamageCheat = 0;
            offKwCanBlink = -1;
            maskKwCanBlink = 0;
            offHeroInvuln = -1;
            maskHeroInvuln = 0;
            nameCache.Clear();
            objNameCache.Clear();
        }
    }

    public void Dispose()
    {
        Detach();
    }

    public bool EnsureAttached(int pid)
    {
        lock (syncLock)
        {
            if (pid <= 0)
            {
                Detach();
                return false;
            }
            if (hProc != IntPtr.Zero && attachedPid == pid)
            {
                if (!IsSynced || uInputPtr == 0 || offHeroInvuln < 0 || offKwCanBlink < 0)
                {
                    int now = Environment.TickCount;
                    if (unchecked(now - lastResolveTick) >= 500)
                    {
                        lastResolveTick = now;
                        ResolveEngineObjects();
                    }
                }
                return IsSynced;
            }

            Detach();
            IntPtr h = OpenProcess(PROCESS_ACCESS, false, pid);
            if (h == IntPtr.Zero) return false;

            uint cBase = FindModuleBase(h, "Core.dll");
            if (cBase == 0)
            {
                CloseHandle(h);
                return false;
            }

            hProc = h;
            attachedPid = pid;
            coreBase = cBase;
            lastResolveTick = Environment.TickCount;
            ResolveEngineObjects();
            return IsSynced;
        }
    }

    static uint FindModuleBase(IntPtr h, string targetName)
    {
        IntPtr[] mods = new IntPtr[512];
        uint needed;
        if (!EnumProcessModules(h, mods, (uint)(mods.Length * IntPtr.Size), out needed)) return 0;
        int count = Math.Min(mods.Length, (int)(needed / (uint)IntPtr.Size));
        StringBuilder sb = new StringBuilder(260);
        for (int i = 0; i < count; i++)
        {
            sb.Length = 0;
            if (GetModuleBaseName(h, mods[i], sb, (uint)sb.Capacity) > 0)
            {
                if (sb.ToString().Equals(targetName, StringComparison.OrdinalIgnoreCase))
                    return (uint)mods[i].ToInt32();
            }
        }
        return 0;
    }

    byte[] ReadBytes(uint addr, int size)
    {
        if (hProc == IntPtr.Zero || addr < 0x10000 || size <= 0) return null;
        byte[] buf = new byte[size];
        int read;
        if (!ReadProcessMemory(hProc, (IntPtr)unchecked((int)addr), buf, size, out read) || read != size) return null;
        return buf;
    }

    bool WriteBytes(uint addr, byte[] buf)
    {
        if (hProc == IntPtr.Zero || addr < 0x10000 || buf == null || buf.Length == 0) return false;
        int written;
        return WriteProcessMemory(hProc, (IntPtr)unchecked((int)addr), buf, buf.Length, out written) && written == buf.Length;
    }

    uint ReadUInt32(uint addr)
    {
        byte[] b = ReadBytes(addr, 4);
        return b == null ? 0 : BitConverter.ToUInt32(b, 0);
    }

    int ReadInt32(uint addr)
    {
        byte[] b = ReadBytes(addr, 4);
        return b == null ? 0 : BitConverter.ToInt32(b, 0);
    }

    float ReadFloat(uint addr)
    {
        byte[] b = ReadBytes(addr, 4);
        return b == null ? 0f : BitConverter.ToSingle(b, 0);
    }

    byte ReadByte(uint addr)
    {
        byte[] b = ReadBytes(addr, 1);
        return b == null ? (byte)0 : b[0];
    }

    bool WriteUInt32(uint addr, uint v) { return WriteBytes(addr, BitConverter.GetBytes(v)); }
    bool WriteInt32(uint addr, int v) { return WriteBytes(addr, BitConverter.GetBytes(v)); }
    bool WriteFloat(uint addr, float v) { return WriteBytes(addr, BitConverter.GetBytes(v)); }
    bool WriteByte(uint addr, byte v) { return WriteBytes(addr, new byte[] { v }); }

    void SetBoolBit(uint objPtr, int offset, uint mask, bool value)
    {
        if (objPtr < 0x10000 || offset < 0 || mask == 0) return;
        uint cur = ReadUInt32(objPtr + (uint)offset);
        uint next = value ? (cur | mask) : (cur & ~mask);
        if (next != cur) WriteUInt32(objPtr + (uint)offset, next);
    }

    bool GetBoolBit(uint objPtr, int offset, uint mask)
    {
        if (objPtr < 0x10000 || offset < 0 || mask == 0) return false;
        return (ReadUInt32(objPtr + (uint)offset) & mask) != 0;
    }

    string GetFName(int idx)
    {
        if (idx < 0) return "";
        string cached;
        if (nameCache.TryGetValue(idx, out cached)) return cached;

        uint namesData = ReadUInt32(coreBase + RVA_GNAMES);
        int namesNum = ReadInt32(coreBase + RVA_GNAMES + 4);
        if (namesData < 0x10000 || idx >= namesNum) return "";

        uint entryPtr = ReadUInt32(namesData + (uint)(idx * 4));
        if (entryPtr < 0x10000) return "";

        byte[] raw = ReadBytes(entryPtr + 0x0C, 128);
        if (raw == null) return "";

        int len = 0;
        while (len + 1 < raw.Length && (raw[len] != 0 || raw[len + 1] != 0)) len += 2;
        string s = Encoding.Unicode.GetString(raw, 0, len);
        nameCache[idx] = s;
        return s;
    }

    string GetObjectName(uint objPtr)
    {
        if (objPtr < 0x10000) return "";
        string cached;
        if (objNameCache.TryGetValue(objPtr, out cached)) return cached;
        int nIdx = ReadInt32(objPtr + OFF_UOBJ_NAME);
        string s = GetFName(nIdx);
        objNameCache[objPtr] = s;
        return s;
    }

    uint[] SnapshotGObjObjects()
    {
        uint objsData = ReadUInt32(coreBase + RVA_GOBJOBJECTS);
        int objsNum = ReadInt32(coreBase + RVA_GOBJOBJECTS + 4);
        if (objsData < 0x10000 || objsNum <= 0 || objsNum > 400000) return null;

        byte[] raw = ReadBytes(objsData, objsNum * 4);
        if (raw == null) return null;

        uint[] list = new uint[objsNum];
        Buffer.BlockCopy(raw, 0, list, 0, raw.Length);
        return list;
    }

    void ResolveEngineObjects()
    {
        uint[] objs = SnapshotGObjObjects();
        if (objs == null) return;

        objNameCache.Clear();

        for (int i = 0; i < objs.Length; i++)
        {
            uint p = objs[i];
            if (p < 0x10000) continue;

            byte[] hdr = ReadBytes(p + OFF_UOBJ_OUTER, 0x10);
            if (hdr == null) continue;
            uint outerPtr = BitConverter.ToUInt32(hdr, 0);
            int nameIdx = BitConverter.ToInt32(hdr, 8);
            uint clsPtr = BitConverter.ToUInt32(hdr, 12);
            if (clsPtr < 0x10000) continue;

            string clsName = GetObjectName(clsPtr);

            if (clsName == "Input")
            {
                uint vp = ReadUInt32(p + OFF_UINPUT_VIEWPORT);
                if (vp >= 0x10000)
                {
                    uInputPtr = p;
                    uViewportPtr = vp;
                }
                continue;
            }

            if (clsName != "ObjectProperty" && clsName != "BoolProperty" && clsName != "ByteProperty" && clsName != "FloatProperty" && clsName != "StructProperty")
                continue;

            string propName = GetFName(nameIdx);
            if (propName != "Actor" && propName != "Pawn" && propName != "bGodMode" &&
                propName != "Physics" && propName != "bCollideWorld" && propName != "bCollideWhenPlacing" &&
                propName != "bCollideActors" && propName != "bBlockActors" && propName != "bBlockPlayers" &&
                propName != "Location" && propName != "Rotation" && propName != "Velocity" &&
                propName != "CollisionHeight" && propName != "CollisionRadius" && propName != "Base" &&
                propName != "Health" && propName != "MaxHealth" && propName != "bTakesDamage" &&
                propName != "bTakesDamageCheat" && propName != "bCanBlink" && propName != "AmInvunerable")
                continue;

            string outerName = GetObjectName(outerPtr);
            int off = ReadInt32(p + OFF_UPROP_OFFSET);
            if (off < 0 || off > 0x6000) continue;

            if (outerName == "Player" && propName == "Actor") offPlayerActor = off;
            else if (outerName == "Controller" && propName == "Pawn") offCtrlPawn = off;
            else if (outerName == "Controller" && propName == "bGodMode" && clsName == "BoolProperty")
            {
                offCtrlGod = off;
                maskCtrlGod = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "Actor" && propName == "Physics") offActorPhysics = off;
            else if (outerName == "Actor" && propName == "bCollideWorld" && clsName == "BoolProperty")
            {
                offActorCollideWorld = off;
                maskActorCollideWorld = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "Actor" && propName == "bCollideWhenPlacing" && clsName == "BoolProperty")
            {
                offActorCollideWhenPlacing = off;
                maskActorCollideWhenPlacing = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "Actor" && propName == "bCollideActors" && clsName == "BoolProperty")
            {
                offActorCollideActors = off;
                maskActorCollideActors = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "Actor" && propName == "bBlockActors" && clsName == "BoolProperty")
            {
                offActorBlockActors = off;
                maskActorBlockActors = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "Actor" && propName == "bBlockPlayers" && clsName == "BoolProperty")
            {
                offActorBlockPlayers = off;
                maskActorBlockPlayers = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "Actor" && propName == "Location") offActorLocation = off;
            else if (outerName == "Actor" && propName == "Rotation") offActorRotation = off;
            else if (outerName == "Actor" && propName == "Velocity") offActorVelocity = off;
            else if (outerName == "Actor" && propName == "CollisionHeight") offActorColHeight = off;
            else if (outerName == "Actor" && propName == "CollisionRadius") offActorColRadius = off;
            else if (outerName == "Actor" && propName == "Base") offActorBase = off;
            else if (outerName == "Pawn" && propName == "Health") offPawnHealth = off;
            else if (outerName == "KWPawn" && propName == "MaxHealth") offKwMaxHealth = off;
            else if (outerName == "KWPawn" && propName == "bTakesDamage" && clsName == "BoolProperty")
            {
                offKwTakesDamage = off;
                maskKwTakesDamage = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "KWPawn" && propName == "bTakesDamageCheat" && clsName == "BoolProperty")
            {
                offKwTakesDamageCheat = off;
                maskKwTakesDamageCheat = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "KWPawn" && propName == "bCanBlink" && clsName == "BoolProperty")
            {
                offKwCanBlink = off;
                maskKwCanBlink = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
            else if (outerName == "ShHeroPawn" && propName == "AmInvunerable" && clsName == "BoolProperty")
            {
                offHeroInvuln = off;
                maskHeroInvuln = ReadUInt32(p + OFF_UBOOL_BITMASK);
            }
        }
    }

    public bool ReadLiveNoclip(out bool inLevel, out bool noclip)
    {
        inLevel = false;
        noclip = false;

        lock (syncLock)
        {
            if (!IsSynced) return false;
            uint pc = ReadUInt32(uViewportPtr + (uint)offPlayerActor);
            if (pc < 0x10000) return true;

            uint pawn = ReadUInt32(pc + (uint)offCtrlPawn);
            if (pawn < 0x10000) return true;

            inLevel = true;
            byte phys = ReadByte(pawn + (uint)offActorPhysics);
            uint cwWord = ReadUInt32(pawn + (uint)offActorCollideWorld);
            bool collideWorld = (cwWord & maskActorCollideWorld) != 0;
            noclip = (phys == 4 && !collideWorld);
            return true;
        }
    }

    public void EnforceGodMode(bool enabled)
    {
        lock (syncLock)
        {
            if (!IsSynced) return;
            uint pc = ReadUInt32(uViewportPtr + (uint)offPlayerActor);
            if (pc < 0x10000) return;

            SetBoolBit(pc, offCtrlGod, maskCtrlGod, enabled);

            uint pawn = ReadUInt32(pc + (uint)offCtrlPawn);
            if (pawn < 0x10000) return;

            SetBoolBit(pawn, offKwTakesDamage, maskKwTakesDamage, !enabled);
            SetBoolBit(pawn, offKwTakesDamageCheat, maskKwTakesDamageCheat, !enabled);
            SetBoolBit(pawn, offHeroInvuln, maskHeroInvuln, enabled);

            if (enabled && offPawnHealth >= 0)
            {
                float maxHp = 100f;
                if (offKwMaxHealth >= 0)
                {
                    float mh = ReadFloat(pawn + (uint)offKwMaxHealth);
                    if (!float.IsNaN(mh) && !float.IsInfinity(mh) && mh >= 10f && mh <= 100000f)
                        maxHp = mh;
                }
                float hp = ReadFloat(pawn + (uint)offPawnHealth);
                if (!float.IsNaN(hp) && !float.IsInfinity(hp) && hp < maxHp)
                {
                    WriteFloat(pawn + (uint)offPawnHealth, maxHp);
                }
            }
        }
    }

    public bool ReadPlayerSpawnOrigin(out uint playerPawn, out float px, out float py, out float footZ, out int yaw, out float colRadius, out bool collideWorld)
    {
        playerPawn = 0;
        px = py = footZ = colRadius = 0f;
        yaw = 0;
        collideWorld = true;

        lock (syncLock)
        {
            if (!IsSynced || offActorLocation < 0 || offActorColHeight < 0) return false;
            uint pc = ReadUInt32(uViewportPtr + (uint)offPlayerActor);
            if (pc < 0x10000) return false;
            uint pawn = ReadUInt32(pc + (uint)offCtrlPawn);
            if (pawn < 0x10000) return false;

            playerPawn = pawn;
            px = ReadFloat(pawn + (uint)offActorLocation);
            py = ReadFloat(pawn + (uint)(offActorLocation + 4));
            float pz = ReadFloat(pawn + (uint)(offActorLocation + 8));
            float ph = ReadFloat(pawn + (uint)offActorColHeight);
            if (float.IsNaN(pz) || float.IsInfinity(pz) || ph <= 0f || ph > 2000f) return false;
            footZ = pz - ph;

            colRadius = (offActorColRadius >= 0) ? ReadFloat(pawn + (uint)offActorColRadius) : 24f;
            if (float.IsNaN(colRadius) || colRadius <= 0f || colRadius > 500f) colRadius = 24f;

            if (offActorRotation >= 0)
                yaw = ReadInt32(pawn + (uint)(offActorRotation + 4));

            uint cwWord = ReadUInt32(pawn + (uint)offActorCollideWorld);
            collideWorld = (cwWord & maskActorCollideWorld) != 0;
            return true;
        }
    }

    public void RestorePlayerCollideWorld(uint playerPawn, bool collideWorld)
    {
        lock (syncLock)
        {
            if (!IsSynced || playerPawn < 0x10000) return;
            SetBoolBit(playerPawn, offActorCollideWorld, maskActorCollideWorld, collideWorld);
        }
    }

    public bool WriteDynamicCommand(string cmd)
    {
        lock (syncLock)
        {
            if (hProc == IntPtr.Zero || uInputPtr == 0 || string.IsNullOrEmpty(cmd)) return false;
            uint fstrAddr = uInputPtr + (uint)(OFF_UINPUT_BINDINGS + KEY_F22 * 12);
            uint dataPtr = ReadUInt32(fstrAddr);
            int arrMax = ReadInt32(fstrAddr + 8);
            if (dataPtr < 0x10000 || cmd.Length + 1 > arrMax) return false;

            byte[] bytes = Encoding.Unicode.GetBytes(cmd + "\0");
            if (!WriteBytes(dataPtr, bytes)) return false;
            return WriteInt32(fstrAddr + 4, cmd.Length + 1);
        }
    }

    public HashSet<uint> FindInstancesOfClass(string className)
    {
        var set = new HashSet<uint>();
        lock (syncLock)
        {
            if (hProc == IntPtr.Zero || coreBase == 0) return set;
            uint[] objs = SnapshotGObjObjects();
            if (objs == null) return set;

            for (int i = 0; i < objs.Length; i++)
            {
                uint p = objs[i];
                if (p < 0x10000) continue;
                uint clsPtr = ReadUInt32(p + OFF_UOBJ_CLASS);
                if (clsPtr < 0x10000) continue;
                string cName = GetObjectName(clsPtr);
                if (cName.Equals(className, StringComparison.OrdinalIgnoreCase))
                {
                    uint outerPtr = ReadUInt32(p + OFF_UOBJ_OUTER);
                    string outerName = GetObjectName(outerPtr);
                    if (!outerName.Equals("SHGame", StringComparison.OrdinalIgnoreCase))
                        set.Add(p);
                }
            }
        }
        return set;
    }

    public uint FindClassObject(string className)
    {
        lock (syncLock)
        {
            if (hProc == IntPtr.Zero || coreBase == 0) return 0;
            uint[] objs = SnapshotGObjObjects();
            if (objs == null) return 0;

            for (int i = 0; i < objs.Length; i++)
            {
                uint p = objs[i];
                if (p < 0x10000) continue;
                uint clsPtr = ReadUInt32(p + OFF_UOBJ_CLASS);
                if (clsPtr < 0x10000) continue;
                if (GetObjectName(clsPtr) != "Class") continue;
                int nIdx = ReadInt32(p + OFF_UOBJ_NAME);
                if (GetFName(nIdx).Equals(className, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
        }
        return 0;
    }

    public bool PatchClassDefaultsForSpawn(uint uClassPtr, out uint defaultsPtr, out bool origCWP, out bool origCW, out bool origBA, out bool origBP, out bool origCA, bool alsoClearCollideActors)
    {
        defaultsPtr = 0;
        origCWP = origCW = origBA = origBP = origCA = false;

        lock (syncLock)
        {
            if (!IsSynced || uClassPtr < 0x10000) return false;
            uint dPtr = ReadUInt32(uClassPtr + OFF_UCLASS_DEFAULTS_DATA);
            int dNum = ReadInt32(uClassPtr + OFF_UCLASS_DEFAULTS_NUM);
            if (dPtr < 0x10000 || dNum < 0x300 || dNum > 0x10000) return false;

            defaultsPtr = dPtr;
            origCWP = GetBoolBit(dPtr, offActorCollideWhenPlacing, maskActorCollideWhenPlacing);
            origCW = GetBoolBit(dPtr, offActorCollideWorld, maskActorCollideWorld);
            origBA = GetBoolBit(dPtr, offActorBlockActors, maskActorBlockActors);
            origBP = GetBoolBit(dPtr, offActorBlockPlayers, maskActorBlockPlayers);
            origCA = GetBoolBit(dPtr, offActorCollideActors, maskActorCollideActors);

            SetBoolBit(dPtr, offActorCollideWhenPlacing, maskActorCollideWhenPlacing, false);
            SetBoolBit(dPtr, offActorCollideWorld, maskActorCollideWorld, false);
            SetBoolBit(dPtr, offActorBlockActors, maskActorBlockActors, false);
            SetBoolBit(dPtr, offActorBlockPlayers, maskActorBlockPlayers, false);
            if (alsoClearCollideActors)
                SetBoolBit(dPtr, offActorCollideActors, maskActorCollideActors, false);
            SetBoolBit(dPtr, offKwCanBlink, maskKwCanBlink, false);
            return true;
        }
    }

    public void RestoreClassDefaultsAfterSpawn(uint defaultsPtr, bool origCWP, bool origCW, bool origBA, bool origBP, bool origCA)
    {
        lock (syncLock)
        {
            if (!IsSynced || defaultsPtr < 0x10000) return;
            SetBoolBit(defaultsPtr, offActorCollideWhenPlacing, maskActorCollideWhenPlacing, origCWP);
            SetBoolBit(defaultsPtr, offActorCollideWorld, maskActorCollideWorld, origCW);
            SetBoolBit(defaultsPtr, offActorBlockActors, maskActorBlockActors, origBA);
            SetBoolBit(defaultsPtr, offActorBlockPlayers, maskActorBlockPlayers, origBP);
            SetBoolBit(defaultsPtr, offActorCollideActors, maskActorCollideActors, origCA);
        }
    }

    public bool StabilizeSpawnedPawn(uint pawnPtr, float px, float py, float playerFootZ, int yaw, float playerColRadius, bool isFlying)
    {
        lock (syncLock)
        {
            if (!IsSynced || pawnPtr < 0x10000 || offActorLocation < 0 || offActorColHeight < 0 || offActorVelocity < 0)
                return false;

            SetBoolBit(pawnPtr, offKwCanBlink, maskKwCanBlink, false);
            SetBoolBit(pawnPtr, offActorCollideWorld, maskActorCollideWorld, true);
            SetBoolBit(pawnPtr, offActorCollideActors, maskActorCollideActors, true);
            SetBoolBit(pawnPtr, offActorBlockActors, maskActorBlockActors, true);
            SetBoolBit(pawnPtr, offActorBlockPlayers, maskActorBlockPlayers, true);

            float colH = ReadFloat(pawnPtr + (uint)offActorColHeight);
            if (float.IsNaN(colH) || colH <= 0f || colH > 1000f) colH = 32f;

            float colR = (offActorColRadius >= 0) ? ReadFloat(pawnPtr + (uint)offActorColRadius) : 24f;
            if (float.IsNaN(colR) || colR <= 0f || colR > 500f) colR = 24f;

            double rad = (yaw & 0xFFFF) * (Math.PI * 2.0 / 65536.0);
            float dist = Math.Max(76f, playerColRadius + colR + 36f);
            float targetX = px + (float)(Math.Cos(rad) * dist);
            float targetY = py + (float)(Math.Sin(rad) * dist);
            float targetZ = isFlying ? (playerFootZ + colH + 45.0f) : (playerFootZ + colH + 2.0f);

            WriteFloat(pawnPtr + (uint)offActorLocation, targetX);
            WriteFloat(pawnPtr + (uint)(offActorLocation + 4), targetY);
            WriteFloat(pawnPtr + (uint)(offActorLocation + 8), targetZ);

            byte curPhys = ReadByte(pawnPtr + (uint)offActorPhysics);
            if (!isFlying && curPhys != 0)
            {
                WriteFloat(pawnPtr + (uint)offActorVelocity, 0f);
                WriteFloat(pawnPtr + (uint)(offActorVelocity + 4), 0f);
                WriteFloat(pawnPtr + (uint)(offActorVelocity + 8), -15.0f);
                WriteByte(pawnPtr + (uint)offActorPhysics, 2);
            }
            return true;
        }
    }

    public void EnsureFallingIfUnbased(uint pawnPtr, bool isFlying)
    {
        lock (syncLock)
        {
            if (!IsSynced || pawnPtr < 0x10000) return;
            SetBoolBit(pawnPtr, offKwCanBlink, maskKwCanBlink, false);
            if (isFlying || offActorBase < 0) return;
            byte phys = ReadByte(pawnPtr + (uint)offActorPhysics);
            uint basePtr = ReadUInt32(pawnPtr + (uint)offActorBase);
            if (phys == 1 && basePtr == 0)
            {
                WriteFloat(pawnPtr + (uint)(offActorVelocity + 8), -15.0f);
                WriteByte(pawnPtr + (uint)offActorPhysics, 2);
            }
        }
    }
}

public class TrainerForm : Form
{
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string cn, string wn);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] p, int sz);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT
    { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT
    { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct HARDWAREINPUT
    { public uint uMsg; public ushort wParamL, wParamH; }

    const uint INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_KEYUP = 0x0002;
    const uint WM_KEYDOWN = 0x0100;
    const uint WM_KEYUP = 0x0101;
    const ushort VK_F22 = 0x85;
    const ushort VK_F23 = 0x86;
    const ushort VK_F24 = 0x87;

    static void PressKeyDown(ushort vk) { INPUT[] i = new INPUT[1]; i[0].type = INPUT_KEYBOARD; i[0].u.ki.wVk = vk; SendInput(1, i, Marshal.SizeOf(typeof(INPUT))); }
    static void PressKeyUp(ushort vk) { INPUT[] i = new INPUT[1]; i[0].type = INPUT_KEYBOARD; i[0].u.ki.wVk = vk; i[0].u.ki.dwFlags = KEYEVENTF_KEYUP; SendInput(1, i, Marshal.SizeOf(typeof(INPUT))); }

    static void PostKeyToGame(IntPtr hwnd, ushort vk)
    {
        PostMessage(hwnd, WM_KEYDOWN, (IntPtr)vk, IntPtr.Zero);
        Thread.Sleep(45);
        PostMessage(hwnd, WM_KEYUP, (IntPtr)vk, IntPtr.Zero);
    }

    static IntPtr FindGameHwnd()
    {
        IntPtr h = FindWindow("WinDrv.WindowsClient", null);
        if (h == IntPtr.Zero) h = FindWindow("UnrealWindow", null);
        if (h == IntPtr.Zero)
        {
            var procs = Process.GetProcessesByName("game");
            if (procs.Length > 0) h = procs[0].MainWindowHandle;
        }
        return h;
    }

    static int GetGamePid(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid != 0) return (int)pid;
        }
        var procs = Process.GetProcessesByName("game");
        return procs.Length > 0 ? procs[0].Id : 0;
    }

    static readonly string[] LevelMaps = {
        "", "1_Shreks_Swamp", "2_Carriage_Hijack",
        "3_The_Hunt_Part1", "3_The_Hunt_Part2", "3_The_Hunt_Part3", "3_The_Hunt_Part4",
        "4_FGM_Office", "4_FGM_PIB", "5_FGM_Donkey",
        "6_Hamlet", "6_Hamlet_Mine", "6_Hamlet_End",
        "7_Prison_Donkey", "8_Prison_PIB", "9_Prison_Shrek",
        "10_Castle_Siege", "11_FGM_Battle",
        "Beanstalk_bonus", "Beanstalk_bonus_dawn", "Beanstalk_bonus_knight"
    };
    static readonly string[] LevelNamesEN = {
        "Main Menu", "Level 1 - Shrek's Swamp", "Level 2 - Carriage Hijack",
        "Level 3 - The Hunt Part 1", "Level 3 - The Hunt Part 2",
        "Level 3 - The Hunt Part 3", "Level 3 - The Hunt Part 4",
        "Level 4 - FGM Office", "Level 4 - PIB",
        "Level 5 - FGM Donkey", "Level 6 - Hamlet",
        "Level 6 - Hamlet Mine", "Level 6 - Hamlet End",
        "Level 7 - Prison Donkey", "Level 8 - Prison PIB",
        "Level 9 - Prison Shrek", "Level 10 - Castle Siege",
        "Level 11 - FGM Battle", "Bonus - Beanstalk",
        "Bonus - Beanstalk Dawn", "Bonus - Beanstalk Knight"
    };
    static readonly string[] LevelNamesRU = {
        "Главное меню", "Уровень 1 - Болото Шрека", "Уровень 2 - Захват кареты",
        "Уровень 3 - Охота Ч.1", "Уровень 3 - Охота Ч.2",
        "Уровень 3 - Охота Ч.3", "Уровень 3 - Охота Ч.4",
        "Уровень 4 - Офис ФКМ", "Уровень 4 - КвБ",
        "Уровень 5 - ФКМ и Осёл", "Уровень 6 - Гамлет",
        "Уровень 6 - Шахта Гамлет", "Уровень 6 - Конец Гамлет",
        "Уровень 7 - Тюрьма Осёл", "Уровень 8 - Тюрьма КвБ",
        "Уровень 9 - Тюрьма Шрек", "Уровень 10 - Осада замка",
        "Уровень 11 - Битва с ФКМ", "Бонус - Бобовый стебель",
        "Бонус - Бобовый стебель (рассвет)", "Бонус - Бобовый стебель (рыцарь)"
    };

    static readonly CharacterDef[] AllCharacters = {
        new CharacterDef("Shrek", "Shrek", "Шрек", "Hero", "shrek", true, false, false, false),
        new CharacterDef("ShrekHuman", "Human Shrek", "Шрек (человек)", "Hero", "humanshrek", true, true, false, false),
        new CharacterDef("Donkey", "Donkey", "Осёл", "Hero", "donkey", true, false, false, false),
        new CharacterDef("Steed", "Steed", "Конь", "Hero", "steed", true, false, false, false),
        new CharacterDef("PIB", "Puss in Boots", "Кот в сапогах", "Hero", "pib", true, false, false, false),
        new CharacterDef("PibWithNecklace", "PIB (Necklace)", "Кот (с ожерельем)", "Hero", "pibnecklace", true, true, false, false),
        new CharacterDef("FionaOgre", "Fiona (Ogre)", "Фиона (огр)", "Hero", "fiona", true, true, false, false),
        new CharacterDef("FionaHuman", "Fiona (Human)", "Фиона (человек)", "Hero", "fionahuman", true, true, false, false),
        new CharacterDef("King", "King Harold", "Король Гарольд", "Hero", "king", true, true, false, false),
        new CharacterDef("PrinceCharming", "Prince Charming", "Принц Чарминг", "Hero", "charming", true, true, false, false),
        new CharacterDef("Mongo", "Mongo (with Shrek)", "Монго (со Шреком)", "Hero", "mongo", true, false, false, false),
        new CharacterDef("MongoWithoutShrek", "Mongo (Solo)", "Монго (без Шрека)", "Hero", "mongowoshrek", true, true, false, false),
        new CharacterDef("ShrekChicken", "Shrek (Chicken)", "Шрек-курица", "Hero", "shrekchicken", true, true, false, false),
        new CharacterDef("ShrekFrog", "Shrek (Frog)", "Шрек-лягушка", "Hero", "shrekfrog", true, true, false, false),
        new CharacterDef("ShrekMouse", "Shrek (Mouse)", "Шрек-мышь", "Hero", "shrekmouse", true, true, false, false),
        new CharacterDef("DonkeyWithBraces", "Donkey (Braces)", "Осёл (в брекетах)", "Hero", "donkeybraces", true, true, false, false),
        new CharacterDef("SHrekWithBottleHEA", "Shrek (Potion)", "Шрек (с зельем)", "Hero", "shrekbottle", true, true, false, false),
        new CharacterDef("DonkeyWithBottleHEA", "Donkey (Potion)", "Осёл (с зельем)", "Hero", "donkeybottle", true, true, false, false),

        new CharacterDef("BossFGM", "Fairy Godmother (Boss)", "Фея-Крёстная (Босс)", "Boss", "", false, false, true, false),
        new CharacterDef("BossPib", "Puss in Boots (Boss)", "Кот в сапогах (Босс)", "Boss", "", false, false, false, false),
        new CharacterDef("BanditBoss", "Bandit Boss", "Главарь разбойников", "Boss", "", false, false, false, false),
        new CharacterDef("FatKnight", "Fat Knight (Boss)", "Толстый рыцарь (Босс)", "Boss", "", false, false, false, false),

        new CharacterDef("Bandit", "Bandit", "Разбойник", "Enemy", "", false, false, false, false),
        new CharacterDef("BanditMelee", "Bandit (Melee)", "Разбойник (ближний бой)", "Enemy", "", false, false, false, false),
        new CharacterDef("BanditSpecial", "Bandit (Special)", "Разбойник (особый)", "Enemy", "", false, false, false, false),
        new CharacterDef("Knight", "Knight", "Рыцарь", "Enemy", "", false, false, false, false),
        new CharacterDef("KnightMelee", "Knight (Melee)", "Рыцарь (ближний бой)", "Enemy", "", false, false, false, false),
        new CharacterDef("HalberdKnight", "Halberd Knight", "Рыцарь с алебардой", "Enemy", "", false, false, false, false),
        new CharacterDef("CastleHallKnight", "Castle Hall Knight", "Рыцарь замка", "Enemy", "", false, false, false, false),
        new CharacterDef("CastleHallKnightBarrel", "Knight (Barrel)", "Рыцарь с бочкой", "Enemy", "", false, false, false, false),
        new CharacterDef("MilkKnight", "Milk Knight", "Молочный рыцарь", "Enemy", "", false, false, false, false),
        new CharacterDef("MongoKnight", "Mongo Knight", "Рыцарь против Монго", "Enemy", "", false, false, false, false),
        new CharacterDef("Elf", "Elf", "Эльф", "Enemy", "", false, false, false, false),
        new CharacterDef("ElfHazMat", "Elf (HazMat)", "Эльф в химзащите", "Enemy", "", false, false, false, false),
        new CharacterDef("ElfHazMatRamp", "Elf (HazMat Ramp)", "Эльф (рампа)", "Enemy", "", false, false, false, false),
        new CharacterDef("ElfProjectile", "Elf (Ranged)", "Эльф-стрелок", "Enemy", "", false, false, false, false),
        new CharacterDef("ElfSlider", "Elf (Slider)", "Эльф-слайдер", "Enemy", "", false, false, false, false),
        new CharacterDef("ElfShower", "Elf (Shower)", "Эльф (душ)", "Enemy", "", false, false, false, false),
        new CharacterDef("Peasant", "Peasant", "Крестьянин", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantTough", "Peasant (Tough)", "Крестьянин (крепкий)", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantMelee", "Peasant (Melee)", "Крестьянин (ближний бой)", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantProjectile", "Peasant (Ranged)", "Крестьянин-метатель", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantLunger", "Peasant (Lunger)", "Крестьянин (выпад)", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantUpEnder", "Peasant (Up-Ender)", "Крестьянин (опрокидыватель)", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantWimp", "Peasant (Wimp)", "Крестьянин (слабый)", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantCoward", "Peasant (Coward)", "Крестьянин (трус)", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantBoy", "Peasant Boy", "Мальчик-крестьянин", "Enemy", "", false, false, false, false),
        new CharacterDef("PeasantGirl", "Peasant Girl", "Девочка-крестьянка", "Enemy", "", false, false, false, false),

        new CharacterDef("GBMan", "Gingy (Gingerbread Man)", "Пряня", "NPC", "", false, false, false, true),
        new CharacterDef("HazMatShrek", "HazMat Shrek", "Шрек в химзащите", "NPC", "", false, false, false, true),
        new CharacterDef("SavePointFairy", "Save Point Fairy", "Фея сохранения", "NPC", "", false, false, true, false),
        new CharacterDef("StinkPixie", "Stink Pixie", "Вонючая пикси", "NPC", "", false, false, true, false),
        new CharacterDef("WheelStealer", "Wheel Stealer", "Вор колёс", "NPC", "", false, false, false, false),
        new CharacterDef("CarHorse", "Carriage Horse", "Лошадь кареты", "NPC", "", false, false, false, false),
        new CharacterDef("Cow", "Cow", "Корова", "NPC", "", false, false, false, false),
        new CharacterDef("ManHatOne", "Citizen (Man 1)", "Житель (мужчина 1)", "NPC", "", false, false, false, false),
        new CharacterDef("ManHatTwo", "Citizen (Man 2)", "Житель (мужчина 2)", "NPC", "", false, false, false, false),
        new CharacterDef("WomanHatOne", "Citizen (Woman 1)", "Жительница (в шляпе)", "NPC", "", false, false, false, false),
        new CharacterDef("WomanNoHat", "Citizen (Woman 2)", "Жительница (без шляпы)", "NPC", "", false, false, false, false),
        new CharacterDef("Prisoner", "Prisoner", "Узник", "NPC", "", false, false, false, false),
        new CharacterDef("PrisonerDig", "Prisoner (Digging)", "Узник (копает)", "NPC", "", false, false, false, false),
        new CharacterDef("PrisonerPushup", "Prisoner (Pushups)", "Узник (отжимается)", "NPC", "", false, false, false, false),
        new CharacterDef("PrisonerShakeBars", "Prisoner (Bars)", "Узник (трясёт решётку)", "NPC", "", false, false, false, false),
        new CharacterDef("PrisonerWeep", "Prisoner (Weeping)", "Узник (плачет)", "NPC", "", false, false, false, false),
        new CharacterDef("CSFGM", "Fairy Godmother (Cutscene)", "Фея-Крёстная (катсцена)", "NPC", "", false, false, false, true),
        new CharacterDef("CSBandit", "Bandit (Cutscene)", "Разбойник (катсцена)", "NPC", "", false, false, false, true),
        new CharacterDef("CSPeasant", "Peasant (Cutscene)", "Крестьянин (катсцена)", "NPC", "", false, false, false, true),
        new CharacterDef("CSPeasantWoman", "Peasant Woman (Cutscene)", "Крестьянка (катсцена)", "NPC", "", false, false, false, true),
        new CharacterDef("CSCitizen", "Citizen (Cutscene)", "Житель (катсцена)", "NPC", "", false, false, false, true),

        new CharacterDef("Chicken", "Chicken", "Курица", "Creature", "", false, false, false, false),
        new CharacterDef("Rat", "Rat", "Крыса", "Creature", "", false, false, false, false),
        new CharacterDef("Spider", "Spider", "Паук", "Creature", "", false, false, false, false),
        new CharacterDef("Bat", "Bat", "Летучая мышь", "Creature", "", false, false, true, false),
        new CharacterDef("frog", "Frog", "Лягушка", "Creature", "", false, false, false, false),
        new CharacterDef("slug", "Slug", "Слизень", "Creature", "", false, false, false, false)
    };

    static readonly string[] Bindings = {
        "F13=SwitchControlToPawn shrek",
        "F14=SwitchControlToPawn humanshrek",
        "F15=SwitchControlToPawn donkey",
        "F16=SwitchControlToPawn steed",
        "F17=SwitchControlToPawn pib",
        "F18=SwitchControlToPawn fiona",
        "F19=SwitchControlToPawn king",
        "F20=SwitchControlToPawn MONGO",
        "F21=SwitchControlToPawn MONGOWITHOUTSHREK",
        "F22=echo " + new string('0', 155),
        "F23=ghost",
        "F24=walk",
        "F12=",
        "Insert=",
        "Delete=walk",
        "Home=AddCoins 100",
        "PageUp=AddCoins 1000",
        "End=AddCoins 10000",
        "PageDown=AddCoins 50000",
        "ScrollLock=ToggleVisibility",
        "NumLock=ToggleHud",
        "GreySlash=summon SHGame.CoinStack",
        "GreyStar="
    };

    static readonly string[] ManagedKeys = {
        "F11", "F12", "F13", "F14", "F15", "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23", "F24",
        "Insert", "Delete", "Home", "PageUp", "End", "PageDown",
        "ScrollLock", "NumLock", "GreySlash", "GreyStar"
    };

    static readonly ushort[] FkVkCodes = { 0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78 };

    readonly ShrekMemory mem = new ShrekMemory();
    readonly object cmdExecLock = new object();
    List<CharacterDef> filteredChars = new List<CharacterDef>();

    bool noclipEnabled, godModeEnabled, noclipShiftDown, noclipSpaceDown;
    bool insertPrev, deletePrev, f12Prev, greyStarPrev;
    int noclipGraceUntilTick;
    bool[] fKeyPrev = new bool[9];
    bool syncedRunningGame;
    string lang = "EN";
    string gameDir, gameExe;

    Label lblTitle, lblAuthor, lblStatus;
    Button btnLangEN, btnLangRU;
    TabControl tabs;
    TabPage tabTrainer, tabExtra, tabLevels;

    Button btnNoclip, btnGodMode;

    GroupBox grpCoins, grpChars, grpExtraFuncs, grpSpawner;
    Label lblCoinsHint, lblCoinsStatus, lblGuide, lblLevelHint, lblSpawnStatus;
    Button btnCoins100, btnCoins1000, btnCoins10000, btnCoins50000;
    ListBox lstLevels, lstChars;
    ComboBox cmbCategory;
    TextBox txtSearch;
    Button btnLaunchLevel, btnSpawnChar, btnSpawnAndPlay;
    Button btnExtraHud, btnExtraCoins, btnExtraPib, btnExtraInvis;
    System.Windows.Forms.Timer loopTimer;

    Color cBg = Color.FromArgb(20, 32, 18);
    Color cHeader = Color.FromArgb(13, 21, 11);
    Color cCard = Color.FromArgb(40, 56, 32);
    Color cAccent = Color.FromArgb(107, 168, 46);
    Color cGreen = Color.FromArgb(76, 153, 40);
    Color cRed = Color.FromArgb(196, 74, 48);
    Color cGold = Color.FromArgb(224, 178, 56);
    Color cText = Color.FromArgb(236, 232, 210);
    Color cMuted = Color.FromArgb(168, 180, 150);

    public TrainerForm()
    {
        string exeDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
        gameDir = exeDir;
        string probe = Path.Combine(gameDir, "System", "game.exe");
        if (!File.Exists(probe))
        {
            gameDir = Path.GetDirectoryName(exeDir);
            probe = Path.Combine(gameDir, "System", "game.exe");
        }
        if (!File.Exists(probe)) gameDir = exeDir;
        gameExe = Path.Combine(gameDir, "System", "game.exe");
        if (!File.Exists(gameExe)) gameExe = "";

        try
        {
            string culture = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToUpper();
            lang = (culture == "RU" || culture == "BE" || culture == "UK" || culture == "KK") ? "RU" : "EN";
        }
        catch { }

        InitializeComponent();
        UpdateLanguage();
        TryDetectGameFromProcess();
        ApplyAllConfigs();
    }

    void InitializeComponent()
    {
        Text = "Shrek 2 Trainer - Made by Islom Sadriddinov";
        Size = new Size(520, 580);
        MinimumSize = MaximumSize = new Size(520, 580);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = cBg;
        StartPosition = FormStartPosition.CenterScreen;

        Font fUI = new Font("Segoe UI", 9.5f);
        Font fBold = new Font("Segoe UI Semibold", 10f);
        Font fH1 = new Font("Segoe UI", 15f, FontStyle.Bold);

        Panel pnlHeader = new Panel { Size = new Size(520, 64), Location = Point.Empty, BackColor = cHeader };
        Controls.Add(pnlHeader);

        lblTitle = new Label { Font = fH1, ForeColor = cAccent, Location = new Point(16, 12), AutoSize = true };
        lblAuthor = new Label { Text = "Made by Islom Sadriddinov", Font = new Font("Segoe UI Italic", 8.5f), ForeColor = cGold, Location = new Point(18, 40), AutoSize = true };
        pnlHeader.Controls.AddRange(new Control[] { lblTitle, lblAuthor });

        btnLangEN = MakeLangBtn("EN", new Point(405, 19));
        btnLangEN.Click += (s, e) => { lang = "EN"; UpdateLanguage(); };
        btnLangRU = MakeLangBtn("RU", new Point(448, 19));
        btnLangRU.Click += (s, e) => { lang = "RU"; UpdateLanguage(); };
        pnlHeader.Controls.AddRange(new Control[] { btnLangEN, btnLangRU });

        Panel pnlDivider = new Panel { Size = new Size(520, 3), Location = new Point(0, 64), BackColor = cGold };
        Controls.Add(pnlDivider);

        lblStatus = new Label { Font = fBold, ForeColor = cRed, Location = new Point(16, 74), Size = new Size(488, 24) };
        Controls.Add(lblStatus);

        tabs = new TabControl { Location = new Point(12, 104), Size = new Size(490, 432), Font = fUI };
        tabTrainer = new TabPage { BackColor = cBg };
        tabExtra = new TabPage { BackColor = cBg };
        tabLevels = new TabPage { BackColor = cBg };
        tabs.Controls.AddRange(new Control[] { tabTrainer, tabExtra, tabLevels });
        Controls.Add(tabs);

        btnNoclip = MakeBtn(new Point(8, 10), new Size(228, 44), fBold, cRed);
        btnNoclip.Click += (s, e) => { if (!CheckGame()) return; ToggleNoclip(); };
        btnGodMode = MakeBtn(new Point(244, 10), new Size(228, 44), fBold, cRed);
        btnGodMode.Click += (s, e) => ToggleGodMode();
        tabTrainer.Controls.AddRange(new Control[] { btnNoclip, btnGodMode });

        grpCoins = new GroupBox { Font = fBold, ForeColor = cGold, Size = new Size(464, 110), Location = new Point(8, 60) };
        tabTrainer.Controls.Add(grpCoins);

        lblCoinsHint = new Label { Font = fUI, ForeColor = cMuted, Location = new Point(12, 22), Size = new Size(440, 18) };
        grpCoins.Controls.Add(lblCoinsHint);

        btnCoins100 = MakeBtn(new Point(12, 46), new Size(104, 32), fBold, cGold);
        btnCoins1000 = MakeBtn(new Point(124, 46), new Size(104, 32), fBold, cGold);
        btnCoins10000 = MakeBtn(new Point(236, 46), new Size(104, 32), fBold, cGold);
        btnCoins50000 = MakeBtn(new Point(348, 46), new Size(104, 32), fBold, cGold);
        foreach (Button b in new[] { btnCoins100, btnCoins1000, btnCoins10000, btnCoins50000 })
            b.ForeColor = Color.FromArgb(30, 24, 8);

        btnCoins100.Click += (s, e) => AddCoinsHotkey(100, "100");
        btnCoins1000.Click += (s, e) => AddCoinsHotkey(1000, "1,000");
        btnCoins10000.Click += (s, e) => AddCoinsHotkey(10000, "10,000");
        btnCoins50000.Click += (s, e) => AddCoinsHotkey(50000, "50,000");

        grpCoins.Controls.AddRange(new Control[] { btnCoins100, btnCoins1000, btnCoins10000, btnCoins50000 });

        lblCoinsStatus = new Label { Font = new Font("Segoe UI Italic", 8.5f), ForeColor = cMuted, Location = new Point(12, 84), Size = new Size(440, 20) };
        grpCoins.Controls.Add(lblCoinsStatus);

        grpChars = new GroupBox
        {
            Font = fBold, ForeColor = cGold,
            Size = new Size(464, 120), Location = new Point(8, 176),
            Text = "Characters"
        };
        tabTrainer.Controls.Add(grpChars);

        string[] charNames = { "Shrek", "H.Shrek", "Donkey", "Steed", "PIB", "Fiona", "King", "Mongo", "M woShrek" };
        for (int i = 0; i < charNames.Length; i++)
        {
            int ci = i;
            int col = i % 3;
            int row = i / 3;
            var b = new Button
            {
                Text = "F" + (ci + 1) + " " + charNames[i],
                Size = new Size(142, 26),
                Location = new Point(12 + col * 149, 24 + row * 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = cCard,
                ForeColor = cText,
                Font = new Font("Segoe UI", 8.5f)
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = cMuted;
            b.Click += (s, e) => SendGameKeyAsync((ushort)(0x7C + ci));
            grpChars.Controls.Add(b);
        }

        lblGuide = new Label { Font = new Font("Consolas", 8.2f), ForeColor = cMuted, Location = new Point(8, 302), Size = new Size(464, 96), BackColor = cCard, Padding = new Padding(8, 5, 8, 5) };
        tabTrainer.Controls.Add(lblGuide);

        grpExtraFuncs = new GroupBox { Font = fBold, ForeColor = cGold, Size = new Size(464, 94), Location = new Point(8, 6) };

        btnExtraHud = MakeBtn(new Point(10, 22), new Size(218, 30), new Font("Segoe UI", 8.8f, FontStyle.Bold), cCard);
        btnExtraCoins = MakeBtn(new Point(236, 22), new Size(218, 30), new Font("Segoe UI", 8.8f, FontStyle.Bold), cCard);
        btnExtraPib = MakeBtn(new Point(10, 56), new Size(218, 30), new Font("Segoe UI", 8.8f, FontStyle.Bold), cCard);
        btnExtraInvis = MakeBtn(new Point(236, 56), new Size(218, 30), new Font("Segoe UI", 8.8f, FontStyle.Bold), cCard);

        foreach (Button b in new[] { btnExtraHud, btnExtraCoins, btnExtraPib, btnExtraInvis })
        {
            b.ForeColor = cText;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = cMuted;
        }

        btnExtraHud.Click += (s, e) => SendGameKeyAsync(0x90);
        btnExtraCoins.Click += (s, e) => SendGameKeyAsync(0x6F);
        btnExtraPib.Click += (s, e) => SpawnCharacterAsync(FindCharacterByClass("PIB"), false);
        btnExtraInvis.Click += (s, e) => SendGameKeyAsync(0x91);

        grpExtraFuncs.Controls.AddRange(new Control[] { btnExtraHud, btnExtraCoins, btnExtraPib, btnExtraInvis });
        tabExtra.Controls.Add(grpExtraFuncs);

        grpSpawner = new GroupBox { Font = fBold, ForeColor = cGold, Size = new Size(464, 294), Location = new Point(8, 104) };
        tabExtra.Controls.Add(grpSpawner);

        cmbCategory = new ComboBox
        {
            Location = new Point(10, 24),
            Size = new Size(160, 24),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = cCard,
            ForeColor = cText,
            Font = new Font("Segoe UI", 8.8f)
        };
        cmbCategory.SelectedIndexChanged += (s, e) => RefreshCharacterList();

        txtSearch = new TextBox
        {
            Location = new Point(178, 24),
            Size = new Size(276, 24),
            BackColor = cCard,
            ForeColor = cText,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9f)
        };
        txtSearch.TextChanged += (s, e) => RefreshCharacterList();

        lstChars = new ListBox
        {
            Location = new Point(10, 54),
            Size = new Size(444, 170),
            BackColor = cCard,
            ForeColor = cText,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9f),
            IntegralHeight = false
        };
        lstChars.SelectedIndexChanged += (s, e) => UpdateSpawnerButtons();
        lstChars.DoubleClick += (s, e) =>
        {
            CharacterDef ch = GetSelectedCharacter();
            if (ch != null) SpawnCharacterAsync(ch, false);
        };

        btnSpawnChar = MakeBtn(new Point(10, 232), new Size(218, 34), fBold, cGreen);
        btnSpawnChar.Click += (s, e) =>
        {
            CharacterDef ch = GetSelectedCharacter();
            if (ch != null) SpawnCharacterAsync(ch, false);
        };

        btnSpawnAndPlay = MakeBtn(new Point(236, 232), new Size(218, 34), fBold, cGold);
        btnSpawnAndPlay.ForeColor = Color.FromArgb(30, 24, 8);
        btnSpawnAndPlay.Click += (s, e) =>
        {
            CharacterDef ch = GetSelectedCharacter();
            if (ch != null && ch.IsHero) SpawnCharacterAsync(ch, true);
        };

        lblSpawnStatus = new Label
        {
            Location = new Point(10, 270),
            Size = new Size(444, 18),
            Font = new Font("Segoe UI Italic", 8.3f),
            ForeColor = cMuted
        };

        grpSpawner.Controls.AddRange(new Control[] { cmbCategory, txtSearch, lstChars, btnSpawnChar, btnSpawnAndPlay, lblSpawnStatus });

        lstLevels = new ListBox { Font = fUI, BackColor = cCard, ForeColor = cText, BorderStyle = BorderStyle.FixedSingle, Location = new Point(8, 8), Size = new Size(464, 290), IntegralHeight = false };
        lstLevels.SelectedIndexChanged += (s, e) => UpdateLevelButtons();
        btnLaunchLevel = MakeBtn(new Point(8, 308), new Size(464, 42), fBold, cGreen);
        btnLaunchLevel.Click += (s, e) => LaunchLevel();
        lblLevelHint = new Label { Font = new Font("Segoe UI Italic", 8.5f), ForeColor = cMuted, Location = new Point(8, 358), Size = new Size(464, 24), TextAlign = ContentAlignment.MiddleCenter };
        tabLevels.Controls.AddRange(new Control[] { lstLevels, btnLaunchLevel, lblLevelHint });

        loopTimer = new System.Windows.Forms.Timer { Interval = 50 };
        loopTimer.Tick += LoopTick;
        loopTimer.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        ReleaseNoclipKeys();
        mem.Dispose();
        base.OnFormClosing(e);
    }

    void SafeInvoke(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); } catch { }
    }

    static CharacterDef FindCharacterByClass(string cls)
    {
        for (int i = 0; i < AllCharacters.Length; i++)
            if (AllCharacters[i].ClassName.Equals(cls, StringComparison.OrdinalIgnoreCase))
                return AllCharacters[i];
        return AllCharacters[0];
    }

    CharacterDef GetSelectedCharacter()
    {
        int idx = lstChars.SelectedIndex;
        if (idx < 0 || idx >= filteredChars.Count) return null;
        return filteredChars[idx];
    }

    string GetCategoryKey(int idx)
    {
        if (idx == 1) return "Hero";
        if (idx == 2) return "Boss";
        if (idx == 3) return "Enemy";
        if (idx == 4) return "NPC";
        if (idx == 5) return "Creature";
        return "All";
    }

    string GetCategoryTag(string cat, bool en)
    {
        if (cat == "Hero") return en ? "Hero" : "Герой";
        if (cat == "Boss") return en ? "Boss" : "Босс";
        if (cat == "Enemy") return en ? "Enemy" : "Враг";
        if (cat == "NPC") return "NPC";
        return en ? "Creature" : "Существо";
    }

    void RefreshCharacterList()
    {
        bool en = lang == "EN";
        string catKey = GetCategoryKey(cmbCategory.SelectedIndex);
        string query = (txtSearch.Text ?? "").Trim();

        CharacterDef prev = GetSelectedCharacter();
        filteredChars.Clear();
        lstChars.BeginUpdate();
        lstChars.Items.Clear();

        int newSel = -1;
        for (int i = 0; i < AllCharacters.Length; i++)
        {
            CharacterDef ch = AllCharacters[i];
            if (catKey != "All" && ch.Category != catKey) continue;
            string disp = en ? ch.NameEN : ch.NameRU;
            if (query.Length > 0 &&
                disp.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                ch.ClassName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                ch.NameEN.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                ch.NameRU.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            filteredChars.Add(ch);
            lstChars.Items.Add("[" + GetCategoryTag(ch.Category, en) + "] " + disp + " (" + ch.ClassName + ")");
            if (prev != null && prev.ClassName == ch.ClassName) newSel = filteredChars.Count - 1;
        }

        if (newSel >= 0) lstChars.SelectedIndex = newSel;
        else if (lstChars.Items.Count > 0) lstChars.SelectedIndex = 0;
        lstChars.EndUpdate();
        UpdateSpawnerButtons();
    }

    void UpdateSpawnerButtons()
    {
        CharacterDef ch = GetSelectedCharacter();
        bool hasSel = ch != null;
        btnSpawnChar.Enabled = hasSel;
        btnSpawnChar.BackColor = hasSel ? cGreen : Color.FromArgb(48, 56, 44);

        bool canPlay = hasSel && ch.IsHero;
        btnSpawnAndPlay.Enabled = canPlay;
        btnSpawnAndPlay.BackColor = canPlay ? cGold : Color.FromArgb(48, 56, 44);
        btnSpawnAndPlay.ForeColor = canPlay ? Color.FromArgb(30, 24, 8) : cMuted;
    }

    void SendGameKeyAsync(ushort vk)
    {
        if (!CheckGame()) return;
        IntPtr hwnd = FindGameHwnd();
        if (hwnd == IntPtr.Zero) return;
        new Thread(() => PostKeyToGame(hwnd, vk)) { IsBackground = true }.Start();
    }

    bool ExecDynamicCommandSync(IntPtr hwnd, string cmd)
    {
        lock (cmdExecLock)
        {
            if (!mem.WriteDynamicCommand(cmd)) return false;
            PostKeyToGame(hwnd, VK_F22);
            Thread.Sleep(50);
            return true;
        }
    }

    void SpawnCharacterAsync(CharacterDef ch, bool switchControl)
    {
        if (ch == null || !CheckGame()) return;
        IntPtr hwnd = FindGameHwnd();
        if (hwnd == IntPtr.Zero) return;
        int pid = GetGamePid(hwnd);
        if (!mem.EnsureAttached(pid))
        {
            lblSpawnStatus.ForeColor = cRed;
            lblSpawnStatus.Text = lang == "EN" ? "Live sync unavailable. Run as same user as game." : "Нет доступа к памяти игры.";
            return;
        }
        if (!mem.HasDynamicExec)
        {
            ApplyAllConfigs();
            lblSpawnStatus.ForeColor = cGold;
            lblSpawnStatus.Text = lang == "EN" ? "Restart Shrek 2 once to activate all-character spawner." : "Перезапустите Шрек 2 один раз для активации спавнера.";
            return;
        }

        string displayName = lang == "EN" ? ch.NameEN : ch.NameRU;
        lblSpawnStatus.ForeColor = cMuted;
        lblSpawnStatus.Text = lang == "EN" ? "Spawning " + displayName + "..." : "Спавн " + displayName + "...";

        new Thread(() =>
        {
            uint playerPawn;
            float px, py, footZ, playerRadius;
            int yaw;
            bool playerCollideWorld;
            bool hasOrigin = mem.ReadPlayerSpawnOrigin(out playerPawn, out px, out py, out footZ, out yaw, out playerRadius, out playerCollideWorld);
            HashSet<uint> before = mem.FindInstancesOfClass(ch.ClassName);

            string fullCls = "SHGame." + ch.ClassName;
            uint uClassPtr = mem.FindClassObject(ch.ClassName);
            uint spawnedPtr = 0;

            Func<uint> pollNewInstance = () =>
            {
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    Thread.Sleep(25);
                    HashSet<uint> after = mem.FindInstancesOfClass(ch.ClassName);
                    foreach (uint p in after)
                    {
                        if (!before.Contains(p)) return p;
                    }
                }
                return 0;
            };

            if (uClassPtr == 0)
            {
                if (!ExecDynamicCommandSync(hwnd, "summon " + fullCls))
                {
                    SafeInvoke(() =>
                    {
                        lblSpawnStatus.ForeColor = cRed;
                        lblSpawnStatus.Text = lang == "EN" ? "Failed to send spawn command." : "Не удалось отправить команду спавна.";
                    });
                    return;
                }

                for (int attempt = 0; attempt < 32; attempt++)
                {
                    Thread.Sleep(30);
                    HashSet<uint> after = mem.FindInstancesOfClass(ch.ClassName);
                    foreach (uint p in after)
                    {
                        if (!before.Contains(p))
                        {
                            spawnedPtr = p;
                            break;
                        }
                    }
                    if (spawnedPtr != 0) break;
                    if (uClassPtr == 0) uClassPtr = mem.FindClassObject(ch.ClassName);
                    if (uClassPtr != 0 && attempt >= 6) break;
                }
            }

            if (spawnedPtr == 0 && uClassPtr != 0)
            {
                if (ch.NeedsController)
                    ExecDynamicCommandSync(hwnd, "set " + fullCls + " ControllerClass class'SHGame.Sh_NPCController'");
                if (switchControl && ch.IsHero && ch.NeedsLabelSet && !string.IsNullOrEmpty(ch.Label))
                    ExecDynamicCommandSync(hwnd, "set " + fullCls + " Label " + ch.Label);

                uint dPtr;
                bool oCWP, oCW, oBA, oBP, oCA;
                bool patched = mem.PatchClassDefaultsForSpawn(uClassPtr, out dPtr, out oCWP, out oCW, out oBA, out oBP, out oCA, false);
                ExecDynamicCommandSync(hwnd, "summon " + fullCls);
                spawnedPtr = pollNewInstance();
                if (patched) mem.RestoreClassDefaultsAfterSpawn(dPtr, oCWP, oCW, oBA, oBP, oCA);

                if (spawnedPtr == 0)
                {
                    patched = mem.PatchClassDefaultsForSpawn(uClassPtr, out dPtr, out oCWP, out oCW, out oBA, out oBP, out oCA, true);
                    ExecDynamicCommandSync(hwnd, "summon " + fullCls);
                    spawnedPtr = pollNewInstance();
                    if (patched) mem.RestoreClassDefaultsAfterSpawn(dPtr, oCWP, oCW, oBA, oBP, oCA);
                }
            }

            bool stabilized = false;
            if (spawnedPtr != 0 && hasOrigin)
            {
                stabilized = mem.StabilizeSpawnedPawn(spawnedPtr, px, py, footZ, yaw, playerRadius, ch.IsFlying);
                Thread.Sleep(75);
                mem.EnsureFallingIfUnbased(spawnedPtr, ch.IsFlying);
            }

            if (spawnedPtr != 0 && switchControl && ch.IsHero && !string.IsNullOrEmpty(ch.Label))
            {
                if (ch.NeedsLabelSet)
                    ExecDynamicCommandSync(hwnd, "set " + fullCls + " Label " + ch.Label);
                Thread.Sleep(90);
                ExecDynamicCommandSync(hwnd, "SwitchControlToPawn " + ch.Label);
            }

            SafeInvoke(() =>
            {
                if (spawnedPtr == 0)
                {
                    lblSpawnStatus.ForeColor = cRed;
                    lblSpawnStatus.Text = lang == "EN"
                        ? "Failed to spawn " + ch.NameEN + " here (try open space)."
                        : "Не удалось заспавнить: " + ch.NameRU + " (попробуйте на открытом месте).";
                    return;
                }
                lblSpawnStatus.ForeColor = cAccent;
                if (switchControl && ch.IsHero)
                {
                    lblSpawnStatus.Text = lang == "EN"
                        ? "Spawned & switched to " + ch.NameEN + "."
                        : "Заспавнен и выбран: " + ch.NameRU + ".";
                }
                else if (stabilized)
                {
                    lblSpawnStatus.Text = lang == "EN"
                        ? "Spawned " + ch.NameEN + " (grounded)."
                        : "Заспавнен: " + ch.NameRU + " (на земле).";
                }
                else
                {
                    lblSpawnStatus.Text = lang == "EN"
                        ? "Spawned " + ch.NameEN + "."
                        : "Заспавнен: " + ch.NameRU + ".";
                }
            });
        }) { IsBackground = true }.Start();
    }

    void ReleaseNoclipKeys()
    {
        if (noclipShiftDown) { PressKeyUp(0x11); noclipShiftDown = false; }
        if (noclipSpaceDown) { PressKeyUp(0x43); noclipSpaceDown = false; }
    }

    Button MakeLangBtn(string t, Point loc)
    {
        var b = new Button { Text = t, Size = new Size(38, 26), Location = loc, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
        b.FlatAppearance.BorderSize = 0; b.BackColor = Color.FromArgb(30, 46, 24);
        return b;
    }

    Button MakeBtn(Point loc, Size sz, Font f, Color bg)
    {
        var b = new Button { Size = sz, Location = loc, FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White, Font = f };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }

    void UpdateToggleButtons()
    {
        bool en = lang == "EN";
        btnNoclip.Text = en
            ? "Noclip: " + (noclipEnabled ? "ENABLED" : "DISABLED")
            : "Сквозь стены: " + (noclipEnabled ? "ВКЛ" : "ВЫКЛ");
        btnNoclip.BackColor = noclipEnabled ? cGreen : cRed;

        btnGodMode.Text = en
            ? "God Mode: " + (godModeEnabled ? "ENABLED" : "DISABLED")
            : "Бессмертие: " + (godModeEnabled ? "ВКЛ" : "ВЫКЛ");
        btnGodMode.BackColor = godModeEnabled ? cGreen : cRed;
    }

    void UpdateLanguage()
    {
        bool en = lang == "EN";
        lblTitle.Text = en ? "SHREK 2 TRAINER" : "ТРЕЙНЕР ШРЕК 2";
        btnLangEN.BackColor = en ? cAccent : Color.FromArgb(30, 46, 24);
        btnLangRU.BackColor = en ? Color.FromArgb(30, 46, 24) : cAccent;
        tabTrainer.Text = en ? "Trainer" : "Трейнер";
        tabExtra.Text = en ? "Extra" : "Доп. Функции";
        tabLevels.Text = en ? "Levels" : "Уровни";
        UpdateToggleButtons();

        grpCoins.Text = en ? "Coins" : "Монеты";
        lblCoinsHint.Text = en ? "One tap = instant AddCoins, no console needed:" : "Одно нажатие = мгновенно, без консоли:";
        btnCoins100.Text = "+100";
        btnCoins1000.Text = en ? "+1,000" : "+1 000";
        btnCoins10000.Text = en ? "+10,000" : "+10 000";
        btnCoins50000.Text = en ? "+50,000" : "+50 000";
        if (string.IsNullOrEmpty(lblCoinsStatus.Text) || lblCoinsStatus.ForeColor == cMuted)
            lblCoinsStatus.Text = en ? "Click a button while in-level to add coins instantly." : "Нажмите кнопку в уровне, чтобы мгновенно добавить монеты.";

        grpChars.Text = en ? "Characters" : "Персонажи";

        lblGuide.Text = en
            ? "Insert / Delete : Noclip Toggle / OFF   F12        : God Mode (Sticky)\n"
            + "F1 - F9         : Switch character      ScrollLock : Invisibility\n"
            + "Home / PgUp     : +100 / +1,000 coins   NumLock    : Toggle HUD\n"
            + "End / PgDn      : +10k / +50k coins     Num / *    : Coins / PIB"
            : "Insert / Delete : Ноуклип Вкл-Выкл/Выкл F12        : Бессмертие (всегда)\n"
            + "F1 - F9         : Смена персонажа       ScrollLock : Невидимость\n"
            + "Home / PgUp     : +100 / +1 000 монет   NumLock    : Скрыть HUD\n"
            + "End / PgDn      : +10k / +50k монет     Num / *    : Монеты / Кот";

        int sel = lstLevels.SelectedIndex;
        lstLevels.Items.Clear();
        foreach (string n in (en ? LevelNamesEN : LevelNamesRU)) lstLevels.Items.Add(n);
        if (sel >= 0 && sel < lstLevels.Items.Count) lstLevels.SelectedIndex = sel;

        btnLaunchLevel.Text = en ? "Launch Level" : "Запустить уровень";
        lblLevelHint.Text = en ? "Select a level and click Launch." : "Выберите уровень и нажмите кнопку.";

        grpExtraFuncs.Text = en ? "Quick Actions" : "Быстрые действия";
        btnExtraHud.Text = en ? "Toggle HUD [NumLock]" : "Скрыть HUD [NumLock]";
        btnExtraCoins.Text = en ? "Spawn Coins [Num /]" : "Спавн монет [Num /]";
        btnExtraPib.Text = en ? "Spawn PIB [Num *]" : "Спавн Кота [Num *]";
        btnExtraInvis.Text = en ? "Invisibility [ScrollLock]" : "Невидимость [ScrollLock]";

        grpSpawner.Text = en ? "Character Spawner (" + AllCharacters.Length + ")" : "Спавнер персонажей (" + AllCharacters.Length + ")";
        btnSpawnChar.Text = en ? "Spawn in Scene" : "Заспавнить в сцену";
        btnSpawnAndPlay.Text = en ? "Spawn && Play (Hero)" : "Заспавнить и играть";
        if (string.IsNullOrEmpty(lblSpawnStatus.Text) || lblSpawnStatus.ForeColor == cMuted)
            lblSpawnStatus.Text = en ? "Select any character to spawn grounded on the floor." : "Выберите персонажа для спавна ровно на пол.";

        int catSel = cmbCategory.SelectedIndex;
        cmbCategory.Items.Clear();
        if (en) cmbCategory.Items.AddRange(new object[] { "All", "Heroes", "Bosses", "Enemies", "NPCs", "Creatures" });
        else cmbCategory.Items.AddRange(new object[] { "Все", "Герои", "Боссы", "Враги", "NPC", "Существа" });
        cmbCategory.SelectedIndex = (catSel >= 0 && catSel < cmbCategory.Items.Count) ? catSel : 0;
        RefreshCharacterList();

        UpdateStatusLabel();
        UpdateLevelButtons();
    }

    void UpdateStatusLabel()
    {
        bool ok = FindGameHwnd() != IntPtr.Zero;
        bool synced = ok && mem.IsSynced;
        if (lang == "EN")
            lblStatus.Text = synced ? "Status: Game Connected (Live Sync)" : (ok ? "Status: Game Connected" : "Status: Waiting for game...");
        else
            lblStatus.Text = synced ? "Статус: Игра подключена (Live Sync)" : (ok ? "Статус: Игра подключена" : "Статус: Ожидание игры...");
        lblStatus.ForeColor = ok ? cAccent : cRed;
    }

    void UpdateLevelButtons()
    {
        bool ok = lstLevels.SelectedIndex >= 0 && gameExe != "" && File.Exists(gameExe);
        btnLaunchLevel.Enabled = ok;
        btnLaunchLevel.BackColor = ok ? cGreen : Color.FromArgb(48, 56, 44);
    }

    bool CheckGame()
    {
        if (FindGameHwnd() != IntPtr.Zero) return true;
        MessageBox.Show(
            lang == "EN" ? "Launch Shrek 2 first!" : "Сначала запустите Шрек 2!",
            "Shrek 2 Trainer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    void ToggleNoclip()
    {
        IntPtr hwnd = FindGameHwnd();
        if (hwnd == IntPtr.Zero) return;

        bool current = noclipEnabled;
        bool inLevel, liveNoclip;
        if (mem.ReadLiveNoclip(out inLevel, out liveNoclip))
        {
            if (!inLevel) return;
            current = liveNoclip;
        }

        bool target = !current;
        ushort vk = target ? VK_F23 : VK_F24;
        new Thread(() => PostKeyToGame(hwnd, vk)) { IsBackground = true }.Start();

        noclipEnabled = target;
        noclipGraceUntilTick = Environment.TickCount + 220;
        if (!noclipEnabled) ReleaseNoclipKeys();
        UpdateToggleButtons();
    }

    void ToggleGodMode()
    {
        godModeEnabled = !godModeEnabled;
        UpdateToggleButtons();
        IntPtr hwnd = FindGameHwnd();
        if (hwnd != IntPtr.Zero)
        {
            int pid = GetGamePid(hwnd);
            if (mem.EnsureAttached(pid))
                mem.EnforceGodMode(godModeEnabled);
        }
    }

    void AddCoinsHotkey(int amount, string amountLabel)
    {
        if (!CheckGame()) return;
        lblCoinsStatus.ForeColor = cMuted;
        lblCoinsStatus.Text = lang == "EN" ? "Sending..." : "Отправка...";

        ushort vk = 0;
        if (amount == 100) vk = 0x24;
        else if (amount == 1000) vk = 0x21;
        else if (amount == 10000) vk = 0x23;
        else if (amount == 50000) vk = 0x22;

        if (vk != 0)
        {
            new Thread(() =>
            {
                IntPtr hwnd = FindGameHwnd();
                if (hwnd == IntPtr.Zero) return;
                PostKeyToGame(hwnd, vk);
                SafeInvoke(() =>
                {
                    lblCoinsStatus.ForeColor = cAccent;
                    lblCoinsStatus.Text = lang == "EN"
                        ? string.Format("Added {0} coins.", amountLabel)
                        : string.Format("Добавлено {0} монет.", amountLabel);
                });
            }) { IsBackground = true }.Start();
        }
    }

    void LaunchLevel()
    {
        int idx = lstLevels.SelectedIndex;
        if (idx < 0 || gameExe == "" || !File.Exists(gameExe)) return;
        ApplyAllConfigs();
        Process.Start(new ProcessStartInfo { FileName = gameExe, WorkingDirectory = Path.GetDirectoryName(gameExe), Arguments = LevelMaps[idx], UseShellExecute = true });
    }

    void TryDetectGameFromProcess()
    {
        if (!string.IsNullOrEmpty(gameExe) && File.Exists(gameExe)) return;
        try
        {
            var procs = Process.GetProcessesByName("game");
            if (procs.Length > 0)
            {
                string exePath = procs[0].MainModule.FileName;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    gameExe = exePath;
                    string sys = Path.GetDirectoryName(exePath);
                    string parent = Path.GetDirectoryName(sys);
                    if (!string.IsNullOrEmpty(parent)) gameDir = parent;
                    UpdateLevelButtons();
                }
            }
        }
        catch { }
    }

    void ApplyAllConfigs()
    {
        string sysDir = (!string.IsNullOrEmpty(gameExe) && File.Exists(gameExe))
            ? Path.GetDirectoryName(gameExe)
            : Path.Combine(gameDir, "System");
        ApplyIniBindings(sysDir);
        ApplyGameIniSettings(sysDir);
    }

    static List<string> CollectIniTargets(string sysDir, string sysFileName, string userFileName)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Action<string> addIfExists = p =>
        {
            if (string.IsNullOrEmpty(p)) return;
            try
            {
                string full = Path.GetFullPath(p);
                if (File.Exists(full) && seen.Add(full)) result.Add(full);
            }
            catch { }
        };

        if (!string.IsNullOrEmpty(sysDir) && Directory.Exists(sysDir))
        {
            addIfExists(Path.Combine(sysDir, sysFileName));
            addIfExists(Path.Combine(sysDir, userFileName));
        }

        var docDirs = new List<string>();
        try { docDirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Shrek 2")); } catch { }
        try
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(profile))
            {
                docDirs.Add(Path.Combine(profile, "Documents", "Shrek 2"));
                docDirs.Add(Path.Combine(profile, "OneDrive", "Documents", "Shrek 2"));
            }
        }
        catch { }

        foreach (string dir in docDirs)
        {
            addIfExists(Path.Combine(dir, userFileName));
        }
        return result;
    }

    static void SetIniKey(List<string> lines, string sectionName, string key, string value)
    {
        string header = "[" + sectionName + "]";
        int secIdx = lines.FindIndex(l => l.Trim().Equals(header, StringComparison.OrdinalIgnoreCase));
        if (secIdx < 0)
        {
            if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
            lines.Add(header);
            lines.Add(key + "=" + value);
            return;
        }

        int insertPos = lines.Count;
        for (int i = secIdx + 1; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.StartsWith("["))
            {
                insertPos = i;
                break;
            }
            if (trimmed.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = key + "=" + value;
                return;
            }
        }
        lines.Insert(insertPos, key + "=" + value);
    }

    static void RemoveIniKey(List<string> lines, string sectionName, string key)
    {
        string header = "[" + sectionName + "]";
        int secIdx = lines.FindIndex(l => l.Trim().Equals(header, StringComparison.OrdinalIgnoreCase));
        if (secIdx < 0) return;
        for (int i = secIdx + 1; i < lines.Count; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.StartsWith("[")) break;
            if (trimmed.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
            {
                lines.RemoveAt(i);
                i--;
            }
        }
    }

    void ApplyIniBindings(string sysDir)
    {
        var targets = CollectIniTargets(sysDir, "DefUser.ini", "User.ini");
        var managedSet = new HashSet<string>(ManagedKeys, StringComparer.OrdinalIgnoreCase);

        foreach (string path in targets)
        {
            try
            {
                var lines = new List<string>(File.ReadAllLines(path, Encoding.Default));
                int inputSec = lines.FindIndex(l => l.Trim().Equals("[Engine.Input]", StringComparison.OrdinalIgnoreCase));
                if (inputSec < 0)
                {
                    if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
                    lines.Add("[Engine.Input]");
                    lines.AddRange(Bindings);
                }
                else
                {
                    int endSec = lines.Count;
                    for (int i = inputSec + 1; i < lines.Count; i++)
                    {
                        if (lines[i].Trim().StartsWith("["))
                        {
                            endSec = i;
                            break;
                        }
                    }
                    for (int i = endSec - 1; i > inputSec; i--)
                    {
                        string trimmed = lines[i].Trim();
                        int eq = trimmed.IndexOf('=');
                        if (eq > 0 && managedSet.Contains(trimmed.Substring(0, eq).Trim()))
                        {
                            lines.RemoveAt(i);
                            endSec--;
                        }
                    }
                    lines.InsertRange(endSec, Bindings);
                }
                EnsureConsoleEnabled(lines);
                File.WriteAllLines(path, lines.ToArray(), Encoding.Default);
            }
            catch { }
        }
    }

    void ApplyGameIniSettings(string sysDir)
    {
        var targets = CollectIniTargets(sysDir, "Default.ini", "game.ini");
        foreach (string path in targets)
        {
            try
            {
                var lines = new List<string>(File.ReadAllLines(path, Encoding.Default));
                SetIniKey(lines, "KWGame.KWVersion", "bDebugEnabled", "True");
                SetIniKey(lines, "SHGame.Version", "bDebugEnabled", "True");
                EnsureConsoleEnabled(lines);
                File.WriteAllLines(path, lines.ToArray(), Encoding.Default);
            }
            catch { }
        }
    }

    static void EnsureConsoleEnabled(List<string> lines)
    {
        SetIniKey(lines, "Engine.Console", "ConsoleKey", "Tilde");
        SetIniKey(lines, "Engine.Console", "bAllowConsole", "True");
        RemoveIniKey(lines, "Engine.Console", "ConsolePlayerMenu");
    }

    void SyncFromGameMemory(int pid)
    {
        if (!mem.EnsureAttached(pid)) return;
        bool inLevel, liveNoclip;
        if (!mem.ReadLiveNoclip(out inLevel, out liveNoclip)) return;

        bool inNoclipGrace = unchecked(Environment.TickCount - noclipGraceUntilTick) < 0;
        bool newNoclip = inNoclipGrace ? noclipEnabled : (inLevel && liveNoclip);
        if (newNoclip != noclipEnabled)
        {
            noclipEnabled = newNoclip;
            if (!noclipEnabled) ReleaseNoclipKeys();
            UpdateToggleButtons();
        }

        if (inLevel && godModeEnabled)
        {
            mem.EnforceGodMode(true);
        }
    }

    void LoopTick(object sender, EventArgs e)
    {
        IntPtr hwnd = FindGameHwnd();
        if (hwnd == IntPtr.Zero)
        {
            syncedRunningGame = false;
            mem.Detach();
            if (noclipEnabled)
            {
                noclipEnabled = false;
                UpdateToggleButtons();
            }
            ReleaseNoclipKeys();
            UpdateStatusLabel();
            return;
        }

        int pid = GetGamePid(hwnd);
        if (!syncedRunningGame)
        {
            syncedRunningGame = true;
            TryDetectGameFromProcess();
            ApplyAllConfigs();
        }

        SyncFromGameMemory(pid);
        UpdateStatusLabel();

        bool focused = GetForegroundWindow() == hwnd;

        bool ins = focused && (GetAsyncKeyState(0x2D) & 0x8000) != 0;
        if (ins && !insertPrev)
        {
            ToggleNoclip();
        }
        insertPrev = ins;

        bool del = focused && (GetAsyncKeyState(0x2E) & 0x8000) != 0;
        if (del && !deletePrev && noclipEnabled)
        {
            noclipEnabled = false;
            ReleaseNoclipKeys();
            UpdateToggleButtons();
        }
        deletePrev = del;

        bool f12 = focused && (GetAsyncKeyState(0x7B) & 0x8000) != 0;
        if (f12 && !f12Prev)
        {
            ToggleGodMode();
        }
        f12Prev = f12;

        bool gstar = focused && (GetAsyncKeyState(0x6A) & 0x8000) != 0;
        if (gstar && !greyStarPrev)
        {
            SpawnCharacterAsync(FindCharacterByClass("PIB"), false);
        }
        greyStarPrev = gstar;

        for (int i = 0; i < FkVkCodes.Length; i++)
        {
            bool pressed = focused && (GetAsyncKeyState(FkVkCodes[i]) & 0x8000) != 0;
            if (pressed && !fKeyPrev[i])
            {
                ushort targetVk = (ushort)(0x7C + i);
                new Thread(() => PostKeyToGame(hwnd, targetVk)) { IsBackground = true }.Start();
            }
            fKeyPrev[i] = pressed;
        }

        if (noclipEnabled && focused)
        {
            bool sh = (GetAsyncKeyState(0x10) & 0x8000) != 0;
            if (sh && !noclipShiftDown) { PressKeyDown(0x11); noclipShiftDown = true; }
            else if (!sh && noclipShiftDown) { PressKeyUp(0x11); noclipShiftDown = false; }

            bool sp = (GetAsyncKeyState(0x20) & 0x8000) != 0;
            if (sp && !noclipSpaceDown) { PressKeyDown(0x43); noclipSpaceDown = true; }
            else if (!sp && noclipSpaceDown) { PressKeyUp(0x43); noclipSpaceDown = false; }
        }
        else
        {
            ReleaseNoclipKeys();
        }
    }

    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new TrainerForm());
    }
}
