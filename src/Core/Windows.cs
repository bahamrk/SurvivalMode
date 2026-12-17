using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SurvivalMode;

public static class Battery
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Status
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public uint BatteryLifeTime, BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BatteryState
    {
        public byte Ac, Present, Charging, Discharging;
        public uint SpareAndTag, Max, Remaining;
        public int Rate;
        public uint Estimate, Alert1, Alert2;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out Status status);

    [DllImport("powrprof.dll")]
    private static extern int CallNtPowerInformation(int level, nint input, uint inputSize, out BatteryState output, uint outputSize);

    [DllImport("powrprof.dll", EntryPoint = "IsPwrHibernateAllowed")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool CanHibernate();

    public static Snapshot Read()
    {
        if (!GetSystemPowerStatus(out var s)) return new(Source.Unknown, null);
        var value = Snapshot.Decode(s.ACLineStatus, s.BatteryFlag, s.BatteryLifePercent, s.BatteryLifeTime);
        const int systemBatteryState = 5;
        if (value.Source == Source.Battery &&
            CallNtPowerInformation(systemBatteryState, 0, 0, out var b, (uint)Marshal.SizeOf<BatteryState>()) == 0 &&
            b.Ac == 0 && b.Present != 0 && b.Charging == 0)
            value = value with { MilliWatts = Snapshot.Rate(b.Discharging != 0, b.Rate) };
        return value;
    }
}

public sealed class WindowsPlans : IPowerPlans
{
    private const string Powr = "powrprof.dll";
    private static readonly Guid Cpu = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid Video = new("7516b95f-f776-4464-8c53-06167f40cc99");
    private static (Guid, Guid) Keys(string id) => id switch
    {
        "PROCTHROTTLEMIN" => (Cpu, new("893dee8e-2bef-41e0-89c6-b55d0929964c")),
        "PROCTHROTTLEMAX" => (Cpu, new("bc5038f7-23e0-4960-96da-33abaf5935ec")),
        "VIDEOIDLE" => (Video, new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e")),
        "PERFBOOSTMODE" => (Cpu, new("be337238-0d82-4146-a960-4f3749d470c7")),
        "PERFEPP" => (Cpu, new("36687f9e-e3a5-4dbf-b1dc-15eb381c6863")),
        "BRIGHTNESS" => (Video, new("aded5e82-b909-4619-9949-f5d71dac0bcb")),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    [DllImport(Powr)] private static extern uint PowerGetActiveScheme(nint key, out nint ptr);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint ptr);
    [DllImport(Powr)] private static extern uint PowerSetActiveScheme(nint key, in Guid id);
    [DllImport(Powr)] private static extern uint PowerDeleteScheme(nint key, in Guid id);
    [DllImport(Powr)] private static extern uint PowerEnumerate(nint key, nint scheme, nint group, uint mode, uint index, out Guid id, ref uint size);
    [DllImport(Powr)] private static extern uint PowerReadFriendlyName(nint key, in Guid id, nint group, nint setting, [Out] byte[] data, ref uint size);
    [DllImport(Powr)] private static extern uint PowerWriteFriendlyName(nint key, in Guid id, nint group, nint setting, byte[] data, uint size);
    [DllImport(Powr)] private static extern uint PowerReadDCValueIndex(nint key, in Guid id, in Guid group, in Guid setting, out uint value);
    [DllImport(Powr)] private static extern uint PowerWriteDCValueIndex(nint key, in Guid id, in Guid group, in Guid setting, uint value);

    private static void Check(uint code, string operation, bool optional = false)
    {
        if (code == 0) return;
        if (optional && code is 2 or 3 or 5 or 50 or 87 or 1168) throw new NotSupportedException(operation);
        throw new Win32Exception((int)code, $"{operation} ({code}) — {new Win32Exception((int)code).Message}");
    }
    public Guid Active()
    {
        Check(PowerGetActiveScheme(0, out var pointer), "PowerGetActiveScheme");
        if (pointer == 0) throw new InvalidOperationException("Windows returned no active scheme.");
        try { return Marshal.PtrToStructure<Guid>(pointer); }
        finally { LocalFree(pointer); }
    }
    public bool Exists(Guid id)
    {
        const uint accessScheme = 16, noMoreItems = 259;
        for (uint i = 0; i < 4096; i++)
        {
            uint size = 16;
            var result = PowerEnumerate(0, 0, 0, accessScheme, i, out var found, ref size);
            if (result == noMoreItems) return false;
            Check(result, "PowerEnumerate");
            if (found == id) return true;
        }
        throw new InvalidOperationException("Power scheme enumeration did not terminate.");
    }
    public string Name(Guid id)
    {
        byte[] data = new byte[8192];
        uint size = (uint)data.Length;
        Check(PowerReadFriendlyName(0, id, 0, 0, data, ref size), "PowerReadFriendlyName");
        return Encoding.Unicode.GetString(data, 0, checked((int)size)).TrimEnd((char)0);
    }
    public void Rename(Guid id, string name)
    {
        var data = Encoding.Unicode.GetBytes(name + (char)0);
        Check(PowerWriteFriendlyName(0, id, 0, 0, data, (uint)data.Length), "PowerWriteFriendlyName");
    }
    public void Clone(Guid original, Guid copy)
    {
        // powercfg accepts a preassigned destination ID, so we can journal before cloning.
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "/duplicatescheme", original.ToString("D"), copy.ToString("D") }
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start powercfg.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(12000))
        {
            if (!process.HasExited) process.Kill();
            process.WaitForExit(3000);
            throw new TimeoutException("powercfg /duplicatescheme timed out.");
        }
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"powercfg /duplicatescheme ({process.ExitCode}): {error.GetAwaiter().GetResult()} {output.GetAwaiter().GetResult()}");
    }
    public void Set(Guid id, Adjustment s)
    {
        var (group, key) = Keys(s.Id);
        Check(PowerReadDCValueIndex(0, id, group, key, out var prior), s.Id + " read", s.Optional);
        var target = s.Bound(prior);
        if (target == prior) return;
        Check(PowerWriteDCValueIndex(0, id, group, key, target), s.Id + " write", s.Optional);
        Check(PowerReadDCValueIndex(0, id, group, key, out var actual), s.Id + " verify", s.Optional);
        if (actual != target) throw new NotSupportedException(s.Id + " value not accepted.");
    }
    public void Activate(Guid id) => Check(PowerSetActiveScheme(0, id), "PowerSetActiveScheme");
    public void Delete(Guid id) => Check(PowerDeleteScheme(0, id), "PowerDeleteScheme");
}

public static class LocalData
{
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SurvivalMode");
    public static string Journal => Path.Combine(Folder, "recovery.json");
    public static FileStream Acquire()
    {
        Directory.CreateDirectory(Folder);
        return new FileStream(Path.Combine(Folder, "session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
}
