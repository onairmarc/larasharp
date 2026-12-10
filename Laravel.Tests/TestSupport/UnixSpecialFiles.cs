using System.Runtime.InteropServices;

namespace Laravel.Tests.TestSupport;

internal static class UnixSpecialFiles
{
    [DllImport("libc", EntryPoint = "mkfifo", SetLastError = true)]
    internal static extern int CreateFifo([MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint mode);
}
