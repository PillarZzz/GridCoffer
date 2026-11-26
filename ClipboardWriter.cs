using System;
using System.Runtime.InteropServices;

namespace AccountBook
{
    internal static class ClipboardWriter
    {
        [DllImport("user32.dll")] public static extern uint GetDoubleClickTime();
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format, IntPtr data);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr memory);

        public static bool TryWrite(IntPtr owner, string value)
        {
            if (owner == IntPtr.Zero || !OpenClipboard(owner))
                return false;
            IntPtr block = IntPtr.Zero;
            try
            {
                const uint movableZeroed = 0x42, unicodeText = 13;
                block = GlobalAlloc(movableZeroed, (UIntPtr)checked((uint)(value.Length + 1) * 2));
                if (block == IntPtr.Zero)
                    throw new OutOfMemoryException();
                IntPtr buffer = GlobalLock(block);
                if (buffer == IntPtr.Zero)
                    return false;
                var chars = value.ToCharArray();
                try
                {
                    Marshal.Copy(chars, 0, buffer, chars.Length);
                }
                finally { Array.Clear(chars, 0, chars.Length); GlobalUnlock(block); }
                if (!EmptyClipboard() || SetClipboardData(unicodeText, block) == IntPtr.Zero)
                    return false;
                block = IntPtr.Zero; // Windows owns the allocation after SetClipboardData succeeds.
                return true;
            }
            finally
            {
                if (block != IntPtr.Zero)
                    GlobalFree(block);
                CloseClipboard();
            }
        }
    }
}
