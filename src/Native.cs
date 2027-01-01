using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Vaiven
{
    public class OpenWindow
    {
        public IntPtr Handle;
        public int Pid;
        public string Title { get; set; }
        public string Key { get; set; }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint Size, Time; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int X, Y; public int Data; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public MOUSEINPUT Mouse; [FieldOffset(0)] public KEYBDINPUT Key; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint Type; public UNION U; }
        [StructLayout(LayoutKind.Sequential)] struct POWER { public byte Line, Battery, Percent, Saver; public int Life, Full; }
        delegate bool EnumProc(IntPtr h, IntPtr l);

        // Solo se usan SetWorkingDirectory y SetPath; el resto ocupa su sitio en la interfaz de Windows.
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            void GetPath(); void GetIDList(); void SetIDList(); void GetDescription(); void SetDescription(); void GetWorkingDirectory();
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void GetArguments(); void SetArguments(); void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd(); void GetIconLocation(); void SetIconLocation(); void SetRelativePath(); void Resolve();
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        /// <summary>Crea un acceso directo (.lnk), o lo cambia si ya existe.</summary>
        public static void Shortcut(string path, string target)
        {
            var link = (IShellLink)new ShellLink();
            link.SetPath(target);
            link.SetWorkingDirectory(Path.GetDirectoryName(target));
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(path, true);
        }

        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER p);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref int size);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);

        public static readonly int OwnPid = Process.GetCurrentProcess().Id;

        public static Point Cursor() { Point p; GetCursorPos(out p); return p; }

        public static uint LastInputTick()
        {
            var i = new LASTINPUTINFO { Size = 8 };
            GetLastInputInfo(ref i);
            return i.Time;
        }

        /// <summary>¿Hay o ha habido un botón del ratón pulsado desde la última consulta?</summary>
        public static bool Clicked()
        {
            bool any = false;
            foreach (int button in new[] { 1, 2, 4, 5, 6 }) any |= GetAsyncKeyState(button) != 0;
            return any;
        }

        public static void KeepAwake(AwakeKind kind)
        {
            SetThreadExecutionState(kind == AwakeKind.Screen ? 0x80000003u : kind == AwakeKind.System ? 0x80000001u : 0x80000000u);
        }

        /// <summary>1 con corriente, 0 con batería, 255 si no se sabe. Percent también vale 255 si no hay batería.</summary>
        public static void Power(out int line, out int percent, out bool saver)
        {
            POWER p;
            bool ok = GetSystemPowerStatus(out p);
            line = ok ? p.Line : 255;
            percent = ok ? p.Percent : 255;
            saver = ok && p.Saver == 1;
        }

        /// <summary>Juego, vídeo o presentación a pantalla completa, según Windows.</summary>
        public static bool Fullscreen()
        {
            int state;
            return SHQueryUserNotificationState(out state) == 0 && state >= 2 && state <= 4;
        }

        public static int ScalePercent(Rectangle screen)
        {
            uint x, y;
            var monitor = MonitorFromPoint(new Point(screen.X + screen.Width / 2, screen.Y + screen.Height / 2), 2);
            return GetDpiForMonitor(monitor, 0, out x, out y) == 0 ? (int)Math.Round(x * 100 / 96.0) : 100;
        }

        /// <summary>SetCursorPos no cuenta como actividad para Windows; SendInput sí. Devuelve false si Windows lo rechaza.</summary>
        public static bool MoveTo(Point p)
        {
            int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
            return Mouse(0xC001, (int)Math.Ceiling((p.X - vx) * 65536.0 / vw), (int)Math.Ceiling((p.Y - vy) * 65536.0 / vh), 0);
        }

        public static void Click(bool right)
        {
            Mouse(right ? 0x0008u : 0x0002u, 0, 0, 0);
            Mouse(right ? 0x0010u : 0x0004u, 0, 0, 0);
        }

        public static void Wheel(int notches, bool horizontal) { Mouse(horizontal ? 0x1000u : 0x0800u, 0, 0, notches * 120); }

        static bool Mouse(uint flags, int x, int y, int data)
        {
            var i = new INPUT { Type = 0 };
            i.U.Mouse = new MOUSEINPUT { X = x, Y = y, Data = data, Flags = flags };
            return Send(i);
        }

        /// <summary>Pulsa y suelta una combinación (modificadores &lt;&lt; 8 | tecla).</summary>
        public static void Press(int combo)
        {
            var keys = new List<int>();
            if ((combo & 0x200) != 0) keys.Add(0x11);
            if ((combo & 0x100) != 0) keys.Add(0x12);
            if ((combo & 0x400) != 0) keys.Add(0x10);
            if ((combo & 0x800) != 0) keys.Add(0x5B);
            keys.Add(combo & 0xFF);
            foreach (int vk in keys) Key(vk, 0);
            keys.Reverse();
            foreach (int vk in keys) Key(vk, 2);
        }

        static void Key(int vk, uint up)
        {
            // Flechas, Inicio, Supr… llevan la marca de tecla extendida; sin ella actúan como el teclado numérico.
            uint extended = vk >= 0x21 && vk <= 0x2E || vk == 0x5B ? 1u : 0u;
            var i = new INPUT { Type = 1 };
            i.U.Key = new KEYBDINPUT { Vk = (ushort)vk, Scan = (ushort)MapVirtualKey((uint)vk, 0), Flags = up | extended };
            Send(i);
        }

        static bool Send(INPUT i) { return SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))) == 1; }

        /// <summary>Ventanas que el usuario ve en su barra de tareas, de delante a atrás.</summary>
        public static List<OpenWindow> Windows()
        {
            var list = new List<OpenWindow>();
            EnumWindows((h, l) =>
            {
                int cloaked;
                if (!IsWindowVisible(h) || (GetWindowLong(h, -20) & 0x80) != 0) return true; // WS_EX_TOOLWINDOW
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                var w = Describe(h);
                if (w != null && w.Pid != OwnPid && w.Title != "" && w.Title != "Program Manager") list.Add(w);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        static OpenWindow Describe(IntPtr h)
        {
            int pid;
            GetWindowThreadProcessId(h, out pid);
            var path = ExePath(pid);
            if (path == null) return null;
            var title = new StringBuilder(256);
            GetWindowText(h, title, 256);
            string name = Path.GetFileNameWithoutExtension(path), t = title.ToString();
            // Las apps de la Tienda comparten proceso: ahí hay que distinguir por título.
            return new OpenWindow { Handle = h, Pid = pid, Title = t, Key = name == "ApplicationFrameHost" ? name + "|" + t : name };
        }

        public static Rectangle Bounds(IntPtr h)
        {
            RECT r;
            if (IsIconic(h) || DwmGetWindowAttribute(h, 9, out r, 16) != 0) return Rectangle.Empty;
            return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        }

        public static OpenWindow Foreground() { return Describe(GetForegroundWindow()); }
        public static OpenWindow Under(Point p) { return Describe(GetAncestor(WindowFromPoint(p), 2)); }

        public static string ExePath(int pid)
        {
            var process = OpenProcess(0x1000, false, pid); // consulta limitada: también sirve con programas de administrador
            if (process == IntPtr.Zero) return null;
            try
            {
                int size = 1024;
                var name = new StringBuilder(size);
                return QueryFullProcessImageName(process, 0, name, ref size) ? name.ToString() : null;
            }
            finally { CloseHandle(process); }
        }
    }
}
