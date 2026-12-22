using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace ROCA_AutoTest
{
    /// <summary>
    /// Captures the game window through Windows (PrintWindow with PW_RENDERFULLCONTENT, which asks DWM for the
    /// composed window, so it works for a Vulkan swapchain and while the window is covered), and writes a PNG.
    /// Waylith's own ScreenCapture read-back does not record on every device, so the harness does not rely on it.
    /// Call from a worker thread: PrintWindow sends a message to the window's thread and waits for it.
    /// </summary>
    internal static class WindowCapture
    {
        private const uint PW_RENDERFULLCONTENT = 2;
        private const uint SRCCOPY = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

        /// <summary>The largest visible top-level window of this process: the game window.</summary>
        public static IntPtr FindGameWindow()
        {
            uint pid = (uint)Process.GetCurrentProcess().Id;
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            EnumWindows((hWnd, _) =>
            {
                GetWindowThreadProcessId(hWnd, out uint owner);
                if (owner == pid && IsWindowVisible(hWnd) && GetWindow(hWnd, 4 /* GW_OWNER */) == IntPtr.Zero && GetWindowRect(hWnd, out RECT r))
                {
                    long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = hWnd;
                    }
                }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        /// <summary>Captures the client area of the game window to a PNG. Returns "ok:&lt;method&gt;", else why it failed.</summary>
        public static string CaptureToPng(string path)
        {
            IntPtr hWnd = FindGameWindow();
            if (hWnd == IntPtr.Zero)
            {
                return "game window not found";
            }
            if (IsIconic(hWnd))
            {
                // A minimized window has no client area to capture: restore it without taking focus.
                ShowWindow(hWnd, 4 /* SW_SHOWNOACTIVATE */);
                System.Threading.Thread.Sleep(500);
            }
            GetWindowRect(hWnd, out RECT win);
            GetClientRect(hWnd, out RECT client);
            int winW = win.Right - win.Left, winH = win.Bottom - win.Top;
            int w = client.Right - client.Left, h = client.Bottom - client.Top;
            if (w <= 0 || h <= 0 || winW <= 0 || winH <= 0)
            {
                return "game window has no area (minimized?)";
            }
            POINT origin = default;
            ClientToScreen(hWnd, ref origin);
            int offX = origin.X - win.Left, offY = origin.Y - win.Top;

            // PrintWindow draws the whole window (frame included); the client area is cut out of it below.
            byte[] full = Grab(winW, winH, hdc => PrintWindow(hWnd, hdc, PW_RENDERFULLCONTENT));
            byte[] bgra = full == null ? null : Crop(full, winW, offX, offY, w, h);
            string how = "PrintWindow";
            if (bgra == null || IsBlank(bgra))
            {
                // Fall back to what is on screen at the window's position (needs the window uncovered).
                IntPtr screen = GetDC(IntPtr.Zero);
                try
                {
                    bgra = Grab(w, h, hdc => BitBlt(hdc, 0, 0, w, h, screen, origin.X, origin.Y, SRCCOPY));
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, screen);
                }
                how = "screen copy";
                if (bgra == null || IsBlank(bgra))
                {
                    return "both PrintWindow and the screen copy came back blank";
                }
            }
            WritePng(path, bgra, w, h);
            return "ok:" + how;
        }

        private static byte[] Grab(int w, int h, Func<IntPtr, bool> draw)
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr mem = CreateCompatibleDC(screen);
            BITMAPINFOHEADER bmi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h, // top-down rows
                biPlanes = 1,
                biBitCount = 32,
            };
            IntPtr dib = CreateDIBSection(screen, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
            IntPtr old = SelectObject(mem, dib);
            try
            {
                if (dib == IntPtr.Zero || !draw(mem))
                {
                    return null;
                }
                byte[] pixels = new byte[w * h * 4];
                Marshal.Copy(bits, pixels, 0, pixels.Length);
                return pixels;
            }
            finally
            {
                SelectObject(mem, old);
                DeleteObject(dib);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }

        private static byte[] Crop(byte[] src, int srcW, int x, int y, int w, int h)
        {
            byte[] dst = new byte[w * h * 4];
            for (int row = 0; row < h; row++)
            {
                Buffer.BlockCopy(src, ((y + row) * srcW + x) * 4, dst, row * w * 4, w * 4);
            }
            return dst;
        }

        /// <summary>All one colour: a capture that returned nothing.</summary>
        private static bool IsBlank(byte[] bgra)
        {
            int step = Math.Max(4, bgra.Length / 4096 / 4 * 4);
            for (int i = step; i < bgra.Length; i += step)
            {
                if (bgra[i] != bgra[0] || bgra[i + 1] != bgra[1] || bgra[i + 2] != bgra[2])
                {
                    return false;
                }
            }
            return true;
        }

        // ---------------------------------------------------------------- PNG

        private static readonly uint[] CrcTable = MakeCrcTable();

        private static uint[] MakeCrcTable()
        {
            uint[] table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                }
                table[n] = c;
            }
            return table;
        }

        private static void WritePng(string path, byte[] bgra, int w, int h)
        {
            byte[] raw = new byte[(w * 3 + 1) * h];
            int o = 0;
            for (int y = 0; y < h; y++)
            {
                raw[o++] = 0; // filter: none
                int i = y * w * 4;
                for (int x = 0; x < w; x++, i += 4)
                {
                    raw[o++] = bgra[i + 2];
                    raw[o++] = bgra[i + 1];
                    raw[o++] = bgra[i];
                }
            }
            byte[] idat;
            using (MemoryStream ms = new MemoryStream())
            {
                using (ZLibStream z = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                {
                    z.Write(raw, 0, raw.Length);
                }
                idat = ms.ToArray();
            }
            using FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write);
            fs.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            byte[] ihdr = new byte[13];
            WriteBE(ihdr, 0, (uint)w);
            WriteBE(ihdr, 4, (uint)h);
            ihdr[8] = 8; // bit depth
            ihdr[9] = 2; // colour type: RGB
            Chunk(fs, "IHDR", ihdr);
            Chunk(fs, "IDAT", idat);
            Chunk(fs, "IEND", Array.Empty<byte>());
        }

        private static void Chunk(Stream s, string type, byte[] data)
        {
            byte[] len = new byte[4];
            WriteBE(len, 0, (uint)data.Length);
            s.Write(len, 0, 4);
            byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
            s.Write(typeBytes, 0, 4);
            s.Write(data, 0, data.Length);
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in typeBytes)
            {
                crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
            }
            foreach (byte b in data)
            {
                crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
            }
            byte[] crcBytes = new byte[4];
            WriteBE(crcBytes, 0, crc ^ 0xFFFFFFFFu);
            s.Write(crcBytes, 0, 4);
        }

        private static void WriteBE(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }
    }
}
