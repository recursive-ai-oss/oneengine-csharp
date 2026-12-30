# Runs a command in Git Bash on Windows, for the scripts in this folder:
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\wpt\run-windows.ps1 "tools/wpt/run-full.sh setup"
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\wpt\run-windows.ps1 "tools/wpt/run-full.sh onerender"
#
# It does two things a plain "bash -lc" does not:
#   - writes the output to a file (-Log, default run-windows.log) and prints its end when the command finishes, because what
#     Git Bash writes to a pipe can be lost under a job runner;
#   - opts the command and every process it starts out of Windows power throttling (EcoQoS). Windows treats processes
#     without a window as background work and keeps them on slow cores, which makes a long run several times slower and
#     turns slow tests into timeouts. The setting is per process and not inherited, so new processes are picked up every
#     half second: every descendant found by parent id, and whatever in this process's job object (a job runner puts each job
#     in one) started after this script. Parent ids alone miss most of them, because Git Bash starts programs through
#     short-lived processes; the start time leaves alone anything that was there before, such as the job runner.
#     It changes nothing on the machine and lasts only as long as those processes.
# The exit code is the command's. The command must not contain double quotes.
param(
    [Parameter(Mandatory = $true)][string]$Command,
    [string]$Log = 'run-windows.log'
)
$ErrorActionPreference = 'Stop'
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Qos {
    [StructLayout(LayoutKind.Sequential)] struct State { public uint Version, ControlMask, StateMask; }
    [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int infoClass, ref State state, int size);
    // ProcessPowerThrottling (4): control execution-speed throttling and turn it off.
    public static bool High(IntPtr process) {
        var state = new State { Version = 1, ControlMask = 1, StateMask = 0 };
        return SetProcessInformation(process, 4, ref state, 12);
    }
    [DllImport("kernel32.dll")] static extern bool QueryInformationJobObject(IntPtr job, int infoClass, IntPtr info, int size, IntPtr returned);
    // The ids of the processes in the job this process belongs to (JobObjectBasicProcessIdList, 3); none outside a job.
    public static int[] JobProcesses() {
        int size = 8 + 4096 * IntPtr.Size;
        IntPtr list = Marshal.AllocHGlobal(size);
        try {
            if (!QueryInformationJobObject(IntPtr.Zero, 3, list, size, IntPtr.Zero)) return new int[0];
            var ids = new int[Marshal.ReadInt32(list, 4)];
            for (int i = 0; i < ids.Length; i++) ids[i] = (int)Marshal.ReadIntPtr(list, 8 + i * IntPtr.Size);
            return ids;
        } finally { Marshal.FreeHGlobal(list); }
    }
}
"@
$bash = Join-Path $env:ProgramFiles 'Git\bin\bash.exe'
$known = @{ $PID = $true }
[void][Qos]::High((Get-Process -Id $PID).Handle)
$info = New-Object System.Diagnostics.ProcessStartInfo
$info.FileName = $bash
$info.Arguments = '-lc "{ ' + $Command + ' ; } > ''' + $Log + ''' 2>&1 < /dev/null"'
$info.UseShellExecute = $false
$info.WorkingDirectory = (Get-Location).Path
$info.EnvironmentVariables['CHERE_INVOKING'] = '1' # a login shell stays in this directory
$main = [System.Diagnostics.Process]::Start($info)
$mainHandle = $main.Handle # opened now, so the exit code can still be read at the end
$known[$main.Id] = $true
[void][Qos]::High($mainHandle)
$names = @{}
$started = (Get-Process -Id $PID).StartTime
function Set-HighQos([int]$id) {
    if ($known[$id]) { return }
    try {
        $found = Get-Process -Id $id -ErrorAction Stop
        if ($found.StartTime -lt $started) { return }
        $known[$id] = $true
        if ([Qos]::High($found.Handle)) { $names[$found.ProcessName] = 1 + $names[$found.ProcessName] }
    } catch { } # already gone
}
while (-not $main.WaitForExit(500)) {
    foreach ($id in [Qos]::JobProcesses()) { Set-HighQos $id }
    foreach ($process in Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId) {
        if ($known[[int]$process.ParentProcessId]) { Set-HighQos ([int]$process.ProcessId) }
    }
}
if (Test-Path $Log) { Get-Content $Log -Tail 8 }
$summary = ($names.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name) $($_.Value)" }) -join ', '
"run-windows: exit $($main.ExitCode); also unthrottled: $summary"
exit $main.ExitCode
