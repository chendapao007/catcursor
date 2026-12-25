# Cat cursor Lite - click-through check.
# Starts the app with a virtual pointer, then asks WindowFromPoint() (the same API Windows uses for hit-testing)
# what window is at that point. If the answer is NOT one of the app's overlay windows, the overlay is click-through.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'dist\CatCursorLite.exe'
$log = Join-Path $PSScriptRoot 'hit.log'
$settingsFile = Join-Path $env:APPDATA 'Cat cursor\settings.json'
$hadSettings = Test-Path $settingsFile
$backup = if ($hadSettings) { [IO.File]::ReadAllText($settingsFile) } else { $null }

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class W {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    public static List<string> List(uint pid) {
        List<string> res = new List<string>();
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == pid) {
                RECT r; GetWindowRect(h, out r);
                StringBuilder sb = new StringBuilder(128); GetClassName(h, sb, 128);
                res.Add(string.Format("0x{0:X} class={1} visible={2} rect=({3},{4})-({5},{6}) ex=0x{7:X8}",
                    h.ToInt64(), sb.ToString(), IsWindowVisible(h), r.L, r.T, r.R, r.B, GetWindowLong(h, -20)));
            }
            return true;
        }, IntPtr.Zero);
        return res;
    }
    public static string Hit(int x, int y) {
        POINT p; p.X = x; p.Y = y;
        IntPtr h = WindowFromPoint(p);
        if (h == IntPtr.Zero) return "0x0";
        uint pid; GetWindowThreadProcessId(h, out pid);
        RECT r; GetWindowRect(h, out r);
        StringBuilder sb = new StringBuilder(128); GetClassName(h, sb, 128);
        return string.Format("0x{0:X} pid={1} class={2} rect=({3},{4})-({5},{6})", h.ToInt64(), pid, sb.ToString(), r.L, r.T, r.R, r.B);
    }
}
'@

try {
    New-Item -ItemType Directory -Force -Path (Split-Path $settingsFile) | Out-Null
    [IO.File]::WriteAllText($settingsFile, '{"hideCursor": false}')
    Remove-Item $log -ErrorAction SilentlyContinue
    $env:CC_DEBUG = '1'; $env:CC_LOG = $log; $env:CC_TEST_QUIT_MS = '3600'; $env:CC_TEST_POINTER = '1200,700'
    $p = Start-Process -FilePath $exe -PassThru
    Start-Sleep -Milliseconds 1800
    "--- windows of pid $($p.Id) ---"
    [W]::List([uint32]$p.Id) | ForEach-Object { $_ }
    "--- WindowFromPoint(1200,700) [virtual pointer on DISPLAY1] ---"
    [W]::Hit(1200, 700)
    "--- WindowFromPoint(3000,1100) [on DISPLAY2, overlay hidden] ---"
    [W]::Hit(3000, 1100)
    $pt = New-Object W+POINT
    [void][W]::GetCursorPos([ref]$pt)
    "--- WindowFromPoint(cursor $($pt.X),$($pt.Y)) ---"
    [W]::Hit($pt.X, $pt.Y)
    if (-not $p.WaitForExit(10000)) { $p.Kill(); "TIMEOUT" } else { "exit=$($p.ExitCode)" }
}
finally {
    Remove-Item Env:CC_TEST_QUIT_MS, Env:CC_TEST_POINTER -ErrorAction SilentlyContinue
    if ($hadSettings) { [IO.File]::WriteAllText($settingsFile, $backup) } else { Remove-Item $settingsFile -ErrorAction SilentlyContinue }
}