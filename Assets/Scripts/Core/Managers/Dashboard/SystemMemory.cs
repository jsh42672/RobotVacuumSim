using System;
using System.Runtime.InteropServices;

/// <summary>시스템 여유 물리 메모리(GB). Windows 외에는 NaN</summary>
public static class SystemMemory
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    class MemoryStatusEx
    {
        public uint dwLength = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
        public uint dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatusEx buffer);
#endif

    public static double AvailableGB()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        try { var m = new MemoryStatusEx(); if (GlobalMemoryStatusEx(m)) return m.ullAvailPhys / (1024.0 * 1024.0 * 1024.0); } catch (Exception) { }
#endif
        return double.NaN;
    }
}
