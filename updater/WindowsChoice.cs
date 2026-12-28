// The window in which the player picks what to install: updates first, then plugins that have come out since, one check box each, and below
// them what has changed. Drawn with the controls of Windows itself, because Unity has no window yet when BepInEx starts the updater.
// Only C# 5 here, as in Windows.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace SpiritIslandKoUpdater
{
    public sealed class Choice
    {
        public bool IsNew;                  // a plugin the player does not have; otherwise an update
        public string Name, Detail;         // '한글 패치', '1.1.9 → 1.1.10' or, for a new one, what it does
        public bool Checked = true;         // at first what the window starts with, then what the player has picked
    }

    sealed class ChoiceWindow
    {
        const int Install = 1, Later = 2, FirstBox = 100;   // 1 and 2: what Enter and Esc send

        readonly List<Choice> choices; readonly List<IntPtr> boxes = new List<IntPtr>();
        public static int Dpi = 0;              // for the test; 0: what Windows says
        readonly int dpi; IntPtr window, install; bool done, agreed;

        // True: install what is checked now. False: not now; the check marks are left as they were.
        public static bool Show(string title, List<Choice> choices, string changes)
        {
            // The game's own program does not ask for the present look of buttons and check boxes; shell32.dll carries a request for it.
            var look = new ActCtx { Size = Marshal.SizeOf(typeof(ActCtx)), Flags = ResourceNameValid | AssemblyDirectoryValid, Source = Path.Combine(Environment.SystemDirectory, "shell32.dll"), Directory = Environment.SystemDirectory, Resource = (IntPtr)124 };
            IntPtr context = CreateActCtxW(ref look), cookie = IntPtr.Zero;
            bool active = context != (IntPtr)(-1) && ActivateActCtx(context, out cookie);
            try { LoadLibraryW("comctl32.dll"); return new ChoiceWindow(choices).Run(title, changes); }
            finally
            {
                if (active) DeactivateActCtx(0, cookie);
                if (context != (IntPtr)(-1)) ReleaseActCtx(context);
            }
        }

        ChoiceWindow(List<Choice> choices)
        {
            this.choices = choices;
            IntPtr screen = GetDC(IntPtr.Zero); dpi = Dpi != 0 ? Dpi : GetDeviceCaps(screen, 88); ReleaseDC(IntPtr.Zero, screen);
        }

        int Px(int size) { return size * dpi / 96; }

        bool Run(string title, string changes)
        {
            string kind = "SpiritIslandKoUpdater" + Environment.TickCount; IntPtr program = GetModuleHandleW(null);
            Procedure procedure = Handle;   // kept alive below for as long as Windows calls it
            var kindOfWindow = new WindowClass { Size = Marshal.SizeOf(typeof(WindowClass)), Call = procedure, Program = program, Cursor = LoadCursorW(IntPtr.Zero, (IntPtr)32512), Icon = LoadIconW(program, (IntPtr)103), Background = GetSysColorBrush(5), Name = kind };
            if (RegisterClassExW(ref kindOfWindow) == 0) throw new IOException("no window class: Windows error " + Marshal.GetLastWin32Error());
            IntPtr font = CreateFontW(-Px(15), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Malgun Gothic"), bold = CreateFontW(-Px(15), 0, 0, 0, 700, 0, 0, 0, 1, 0, 0, 5, 0, "Malgun Gothic");
            try
            {
                const int Width = 520, Side = 20, Mark = 22;   // Mark: the square of a check box and the gap behind it
                var style = Caption | SystemMenu; uint extra = TopMost | DialogFrame;
                window = CreateWindowExW(extra, kind, title, style, 0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, program, IntPtr.Zero);
                if (window == IntPtr.Zero) throw new IOException("no window: Windows error " + Marshal.GetLastWin32Error());
                var texts = new string[choices.Count]; var heights = new int[choices.Count]; int rows = 0, groups = 0;
                for (int i = 0; i < choices.Count; i++) { texts[i] = Lines(choices[i].Name + "   " + choices[i].Detail, Px(Width - 2 * Side - 4 - Mark), font, out heights[i]); rows += heights[i] + 4; }
                for (int group = 0; group < 2; group++) { int n = 0; foreach (var c in choices) if (c.IsNew == (group == 1)) n++; if (n > 0) groups++; }
                // what does not fit on a small screen is taken from the height of the changes, which can scroll
                int most = GetSystemMetrics(1) * 96 / dpi - 90 - (16 + rows + 38 * groups + 38 + 18 + 34 + 16), room = most > 170 ? 170 : most < 50 ? 50 : most;
                int y = 16;
                for (int group = 0; group < 2; group++)
                {
                    bool isNew = group == 1; bool first = true;
                    for (int i = 0; i < choices.Count; i++)
                    {
                        var choice = choices[i];
                        if (choice.IsNew != isNew) continue;
                        if (first) { if (y > 16) y += 10; Add("STATIC", isNew ? "새로 나온 플러그인" : "업데이트", NoPrefix, 0, Side, y, Width - 2 * Side, 24, 0, bold, program); y += 28; first = false; }
                        IntPtr box = Add("BUTTON", texts[i].Replace("&", "&&"), AutoCheckBox | TabStop | (heights[i] > 24 ? ManyLines | AtTop : 0), 0, Side + 4, y, Width - 2 * Side - 4, heights[i], FirstBox + i, font, program);
                        SendMessageW(box, 0xF1, (IntPtr)(choice.Checked ? 1 : 0), IntPtr.Zero);
                        boxes.Add(box); y += heights[i] + 4;
                    }
                }
                if (changes != "")
                {
                    y += 10; Add("STATIC", "바뀐 점", NoPrefix, 0, Side, y, Width - 2 * Side, 24, 0, bold, program); y += 28;
                    Add("EDIT", changes.Replace("\r", "").Replace("\n", "\r\n"), MultiLine | ReadOnly | VerticalScroll | TabStop, SunkenEdge, Side, y, Width - 2 * Side, room, 0, font, program); y += room;
                }
                y += 18;
                install = Add("BUTTON", "선택한 것 설치", DefaultButton | TabStop, 0, Width - Side - 100 - 10 - 140, y, 140, 34, Install, font, program);
                Add("BUTTON", "나중에", TabStop, 0, Width - Side - 100, y, 100, 34, Later, font, program);
                y += 34 + 16;
                Refresh();

                var r = new Rect { Right = Px(Width), Bottom = Px(y) }; AdjustWindowRectEx(ref r, style, false, extra);
                int w = r.Right - r.Left, h = r.Bottom - r.Top;
                SetWindowPos(window, IntPtr.Zero, Math.Max(0, (GetSystemMetrics(0) - w) / 2), Math.Max(0, (GetSystemMetrics(1) - h) / 2), w, h, 0x4);
                ShowWindow(window, 5); SetForegroundWindow(window); SetFocus(install);
                Message m;
                while (!done && GetMessageW(out m, IntPtr.Zero, 0, 0) > 0)
                    if (!IsDialogMessageW(window, ref m)) { TranslateMessage(ref m); DispatchMessageW(ref m); }
                return agreed;
            }
            finally
            {
                if (window != IntPtr.Zero) DestroyWindow(window);
                DeleteObject(font); DeleteObject(bold); UnregisterClassW(kind, program);
                GC.KeepAlive(procedure);
            }
        }

        // Broken between words where it is too wide (in pixels). Left to itself, Windows breaks Korean in the middle of a word. height: 24 for one line.
        string Lines(string text, int width, IntPtr font, out int height)
        {
            IntPtr screen = GetDC(IntPtr.Zero), former = SelectObject(screen, font); string done = "", line = ""; height = 24;
            foreach (string word in text.Split(' '))
            {
                string longer = line == "" ? word : line + " " + word; Extent size;
                GetTextExtentPoint32W(screen, longer, longer.Length, out size);
                if (size.Width <= width || line.Trim() == "") { line = longer; continue; }
                done += line.TrimEnd(' ') + "\n"; line = word; height += (size.Height * 96 + dpi - 1) / dpi;
            }
            SelectObject(screen, former); ReleaseDC(IntPtr.Zero, screen);
            return done + line;
        }

        IntPtr Add(string kind, string text, uint style, uint extra, int x, int y, int width, int height, int id, IntPtr font, IntPtr program)
        {
            IntPtr control = CreateWindowExW(extra, kind, text, style | Child | Visible, Px(x), Px(y), Px(width), Px(height), window, (IntPtr)id, program, IntPtr.Zero);
            if (control == IntPtr.Zero) throw new IOException("no " + kind + ": Windows error " + Marshal.GetLastWin32Error());
            SendMessageW(control, 0x30, font, (IntPtr)1);
            return control;
        }

        bool IsChecked(int box) { return SendMessageW(boxes[box], 0xF0, IntPtr.Zero, IntPtr.Zero) == (IntPtr)1; }

        void Refresh()   // nothing checked: nothing to install
        {
            bool any = false;
            for (int i = 0; i < boxes.Count; i++) any |= IsChecked(i);
            EnableWindow(install, any);
        }

        IntPtr Handle(IntPtr target, uint message, IntPtr a, IntPtr b)
        {
            if (message == 0x111)   // a button or a check box
            {
                int id = (int)(a.ToInt64() & 0xFFFF), what = (int)(a.ToInt64() >> 16 & 0xFFFF);
                if (id == Later) done = true;
                else if (id == Install && IsWindowEnabled(install))
                {
                    int n = 0;
                    for (int group = 0; group < 2; group++) foreach (var c in choices) if (c.IsNew == (group == 1)) c.Checked = IsChecked(n++);
                    agreed = done = true;
                }
                else if (id >= FirstBox && what == 0) Refresh();
                return IntPtr.Zero;
            }
            if (message == 0x10) { done = true; return IntPtr.Zero; }          // the X
            if (message == 0x400) return (IntPtr)(0x534B0000 | Install);       // which button Enter stands for
            if (message == 0x138) { SetBkMode(a, 1); return GetSysColorBrush(5); }   // labels, check boxes and the text on the same white
            return DefWindowProcW(target, message, a, b);
        }

        const uint Caption = 0x00C00000, SystemMenu = 0x00080000, Child = 0x40000000, Visible = 0x10000000, TabStop = 0x00010000, VerticalScroll = 0x00200000;
        const uint TopMost = 0x8, DialogFrame = 0x1, SunkenEdge = 0x200, NoPrefix = 0x80, DefaultButton = 0x1, AutoCheckBox = 0x3, ManyLines = 0x2000, AtTop = 0x400;
        const uint MultiLine = 0x4, ReadOnly = 0x800;
        const uint AssemblyDirectoryValid = 0x4, ResourceNameValid = 0x8;

        delegate IntPtr Procedure(IntPtr window, uint message, IntPtr a, IntPtr b);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WindowClass { public int Size; public uint Style; public Procedure Call; public int ClassExtra, WindowExtra; public IntPtr Program, Icon, Cursor, Background; public string Menu, Name; public IntPtr SmallIcon; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ActCtx { public int Size; public uint Flags; public string Source; public ushort Architecture, Language; public string Directory; public IntPtr Resource; public string Application; public IntPtr Module; }
        [StructLayout(LayoutKind.Sequential)] struct Message { public IntPtr Window; public uint Number; public IntPtr A, B; public uint Time; public int X, Y; public uint Private; }
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Extent { public int Width, Height; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateActCtxW(ref ActCtx context);
        [DllImport("kernel32.dll")] static extern bool ActivateActCtx(IntPtr context, out IntPtr cookie);
        [DllImport("kernel32.dll")] static extern bool DeactivateActCtx(uint flags, IntPtr cookie);
        [DllImport("kernel32.dll")] static extern void ReleaseActCtx(IntPtr context);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassExW(ref WindowClass c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool UnregisterClassW(string name, IntPtr program);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowExW(uint extra, string kind, string text, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr id, IntPtr program, IntPtr data);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr a, IntPtr b);
        [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr a, IntPtr b);
        [DllImport("user32.dll")] static extern int GetMessageW(out Message m, IntPtr window, uint from, uint to);
        [DllImport("user32.dll")] static extern bool IsDialogMessageW(IntPtr window, ref Message m);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref Message m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref Message m);
        [DllImport("user32.dll")] static extern bool AdjustWindowRectEx(ref Rect r, uint style, bool menu, uint extra);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr window);
        [DllImport("user32.dll")] static extern bool EnableWindow(IntPtr window, bool on);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int what);
        [DllImport("user32.dll")] static extern IntPtr GetSysColorBrush(int what);
        [DllImport("user32.dll")] static extern IntPtr LoadCursorW(IntPtr program, IntPtr name);
        [DllImport("user32.dll")] static extern IntPtr LoadIconW(IntPtr program, IntPtr name);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int what);
        [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr thing);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextExtentPoint32W(IntPtr dc, string text, int length, out Extent size);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr thing);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitch, string name);
    }
}
