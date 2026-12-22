using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BridgeOne;

/// <summary>Sorgt dafür, dass Windows Codex mit beendet, egal wie BridgeOne endet (auch bei Absturz).</summary>
static class ChildGuard
{
    static readonly nint job = Create();

    static nint Create()
    {
        var handle = CreateJobObject(0, null);
        var info = new ExtendedLimit { Basic = { LimitFlags = 0x2000 } }; // KILL_ON_JOB_CLOSE
        SetInformationJobObject(handle, 9, ref info, Marshal.SizeOf<ExtendedLimit>());
        return handle;
    }

    public static void Attach(Process process) => AssignProcessToJobObject(job, process.Handle);

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimit
    {
        public long PerProcessTime, PerJobTime; public uint LimitFlags; public nuint MinWorkingSet, MaxWorkingSet;
        public uint ActiveProcesses; public nuint Affinity; public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimit
    {
        public BasicLimit Basic; public ulong Io1, Io2, Io3, Io4, Io5, Io6;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateJobObject(nint security, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint job, int kind, ref ExtendedLimit info, int size);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint job, nint process);
}
