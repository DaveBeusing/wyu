using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public sealed class ReferenceSkyTraceJob : IDisposable
{
    private const int BasicAccountingInformation = 1;
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;
    private const uint CreateSuspended = 0x00000004;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint CreateNoWindow = 0x08000000;
    private const uint WaitObject = 0;
    private const uint WaitTimeout = 258;

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        internal long ProcessTime, JobTime;
        internal uint Flags;
        internal UIntPtr Min, Max;
        internal uint ProcessLimit;
        internal UIntPtr Affinity;
        internal uint Priority, Scheduling;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters { internal ulong A, B, C, D, E, F; }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        internal BasicLimits Basic;
        internal IoCounters Io;
        internal UIntPtr Process, Job, PeakProcess, PeakJob;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobAccounting
    {
        internal long User, Kernel, PeriodUser, PeriodKernel;
        internal uint Faults, Total, Active, Terminated;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        internal uint Size;
        internal IntPtr Reserved, Desktop, Title;
        internal uint X, Y, Width, Height, CharsX, CharsY, Fill, Flags;
        internal ushort Show, ReservedSize;
        internal IntPtr ReservedData, In, Out, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        internal IntPtr Process, Thread;
        internal uint Pid, Tid;
    }

    private IntPtr _job, _process;
    private bool _assigned;

    public ReferenceSkyTraceJob()
    {
        if (IntPtr.Size != 8 || Marshal.SizeOf<JobLimits>() != 144 ||
            Marshal.SizeOf<JobAccounting>() != 48 || Marshal.SizeOf<StartupInfo>() != 104)
            throw new PlatformNotSupportedException("The trace worker requires the Windows x64 job ABI.");

        _job = CreateJobObjectW(IntPtr.Zero, null);
        if (_job == IntPtr.Zero) throw Error("Create the trace job");
        var limits = new JobLimits();
        limits.Basic.Flags = KillOnJobClose;
        if (!SetInformationJobObject(_job, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<JobLimits>()))
        {
            var error = Error("Set trace job limits");
            Dispose();
            throw error;
        }
    }

    public void Start(string executable, string encodedCommand, string directory, string environment)
    {
        if (_process != IntPtr.Zero) throw new InvalidOperationException("The trace worker already exists.");
        var startup = new StartupInfo { Size = (uint)Marshal.SizeOf<StartupInfo>() };
        var commandLine = new StringBuilder("\"" + executable + "\" -NoProfile -NonInteractive -EncodedCommand " + encodedCommand);
        var environmentBlock = Marshal.StringToHGlobalUni(environment);
        ProcessInfo created;
        try
        {
            if (!CreateProcessW(executable, commandLine, IntPtr.Zero, IntPtr.Zero, false,
                CreateSuspended | CreateUnicodeEnvironment | CreateNoWindow, environmentBlock, directory, ref startup, out created))
                throw Error("Create the suspended trace worker");
        }
        finally { Marshal.FreeHGlobal(environmentBlock); }

        _process = created.Process;
        try
        {
            if (!AssignProcessToJobObject(_job, _process)) throw Error("Assign the suspended trace worker to its job");
            _assigned = true;
            if (ResumeThread(created.Thread) == uint.MaxValue) throw Error("Resume the assigned trace worker");
        }
        finally { CloseHandle(created.Thread); }
    }

    public bool WaitForRoot(uint milliseconds)
    {
        if (_process == IntPtr.Zero) return true;
        uint result = WaitForSingleObject(_process, milliseconds);
        if (result == WaitObject || result == WaitTimeout) return result == WaitObject;
        throw Error("Wait for the owned trace worker");
    }

    public uint ExitCode
    {
        get
        {
            if (!GetExitCodeProcess(_process, out uint code)) throw Error("Read the trace worker exit code");
            return code;
        }
    }

    public bool IsEmpty()
    {
        if (!QueryInformationJobObject(_job, BasicAccountingInformation, out JobAccounting usage,
            (uint)Marshal.SizeOf<JobAccounting>(), IntPtr.Zero)) throw Error("Read trace job accounting");
        return usage.Active == 0 && WaitForRoot(0);
    }

    public bool TerminateAndWait(int milliseconds)
    {
        if (!_assigned && !WaitForRoot(0) && !TerminateProcess(_process, 1))
        {
            var error = Error("Terminate the unassigned suspended worker");
            if (!WaitForRoot(0)) throw error;
        }
        if (!TerminateJobObject(_job, 1))
        {
            var error = Error("Terminate the owned trace job");
            if (!IsEmpty()) throw error;
        }
        var clock = Stopwatch.StartNew();
        while (!IsEmpty() && clock.ElapsedMilliseconds < milliseconds) Thread.Sleep(20);
        return IsEmpty();
    }

    public void Dispose()
    {
        if (_job != IntPtr.Zero) { CloseHandle(_job); _job = IntPtr.Zero; }
        if (_process != IntPtr.Zero) { CloseHandle(_process); _process = IntPtr.Zero; }
    }

    private static Win32Exception Error(string operation) => new Win32Exception(Marshal.GetLastWin32Error(), operation);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr attributes, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits value, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryInformationJobObject(IntPtr job, int kind, out JobAccounting value, uint size, IntPtr returned);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool CreateProcessW(string app, StringBuilder command, IntPtr processAttributes,
        IntPtr threadAttributes, bool inherit, uint flags, IntPtr environment, string directory,
        ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateJobObject(IntPtr job, uint code);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
