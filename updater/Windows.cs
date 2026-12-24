// The two things the updater asks of Windows itself: files over HTTPS (WinHTTP) and a question (message box). Unity's own HTTPS
// needs parts of the engine that are not running yet when BepInEx starts the updater. For a Mac see Mac.cs. On other systems these
// DLLs are missing; the updater then writes that to the log and does nothing.
// Only C# 5 here, so that the compiler inside Windows can build this file by itself (tools/verify/updater/wintest.ps1).
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace SpiritIslandKoUpdater
{
    static class Windows
    {
        // GET over HTTPS. Redirects are followed (GitHub answers with two), the proxy settings of Windows are used. wait: longest
        // silence in milliseconds, most: longest time for the whole file. Anything but '200 OK' throws.
        public static byte[] Download(string address, int maxSize, int wait, int most)
        {
            var url = new Uri(address);
            if (url.Scheme != "https") throw new ArgumentException("not an https address: " + address);
            var clock = Stopwatch.StartNew();
            IntPtr session = IntPtr.Zero, connection = IntPtr.Zero, request = IntPtr.Zero;
            try
            {
                session = WinHttpOpen("SpiritIslandKoUpdater", AutomaticProxy, null, null, 0);
                Check(session != IntPtr.Zero);
                Check(WinHttpSetTimeouts(session, wait, wait, wait, wait));
                connection = WinHttpConnect(session, url.Host, (ushort)url.Port, 0);
                Check(connection != IntPtr.Zero);
                request = WinHttpOpenRequest(connection, "GET", url.PathAndQuery, null, null, IntPtr.Zero, Secure);
                Check(request != IntPtr.Zero);
                Check(WinHttpSendRequest(request, null, 0, IntPtr.Zero, 0, 0, UIntPtr.Zero));
                Check(WinHttpReceiveResponse(request, IntPtr.Zero));
                uint status, four = 4;
                Check(WinHttpQueryHeaders(request, StatusCodeAsNumber, IntPtr.Zero, out status, ref four, IntPtr.Zero));
                if (status != 200) throw new IOException("the server answered " + status + " for " + address);
                var content = new MemoryStream(); var buffer = new byte[64 << 10];
                for (;;)
                {
                    uint got;
                    Check(WinHttpReadData(request, buffer, (uint)buffer.Length, out got));
                    if (got == 0) return content.ToArray();
                    content.Write(buffer, 0, (int)got);
                    if (content.Length > maxSize) throw new IOException("the file is too large: " + address);
                    if (clock.ElapsedMilliseconds > most) throw new IOException("the download takes too long: " + address);
                }
            }
            finally
            {
                if (request != IntPtr.Zero) WinHttpCloseHandle(request);
                if (connection != IntPtr.Zero) WinHttpCloseHandle(connection);
                if (session != IntPtr.Zero) WinHttpCloseHandle(session);
            }
        }

        // Yes or no; the game waits meanwhile. In front of everything, because the game has no window of its own yet.
        public static bool Ask(string title, string text) { return MessageBoxW(IntPtr.Zero, text, title, YesNo | InformationIcon | InFront) == Yes; }
        public static void Tell(string title, string text) { MessageBoxW(IntPtr.Zero, text, title, WarningIcon | InFront); }

        // 12002: no answer in time, 12007: name not found (usually offline), 12029: no connection, 12175: HTTPS refused
        static void Check(bool done) { if (!done) throw new IOException("Windows error " + Marshal.GetLastWin32Error()); }

        const uint AutomaticProxy = 4, Secure = 0x00800000, StatusCodeAsNumber = 19 | 0x20000000;
        const uint YesNo = 0x4, WarningIcon = 0x30, InformationIcon = 0x40, InFront = 0x10000 | 0x40000;   // foreground, topmost
        const int Yes = 6;

        [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr WinHttpOpen(string agent, uint proxyKind, string proxy, string bypass, uint flags);
        [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpSetTimeouts(IntPtr session, int resolve, int connect, int send, int receive);
        [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr WinHttpConnect(IntPtr session, string server, ushort port, uint reserved);
        [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr WinHttpOpenRequest(IntPtr connection, string verb, string path, string version, string referrer, IntPtr acceptTypes, uint flags);
        [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool WinHttpSendRequest(IntPtr request, string headers, uint headersLength, IntPtr optional, uint optionalLength, uint totalLength, UIntPtr context);
        [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpReceiveResponse(IntPtr request, IntPtr reserved);
        [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpQueryHeaders(IntPtr request, uint what, IntPtr name, out uint value, ref uint length, IntPtr index);
        [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpReadData(IntPtr request, [Out] byte[] buffer, uint length, out uint got);
        [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpCloseHandle(IntPtr handle);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int MessageBoxW(IntPtr owner, string text, string title, uint kind);
    }
}
