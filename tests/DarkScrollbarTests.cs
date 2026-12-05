using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SpeechRestruct;

internal static class DarkScrollbarTests
{
    [STAThread]
    private static int Main()
    {
        Application.EnableVisualStyles();
        using (var form = new Form { ClientSize = new Size(620, 400), ShowInTaskbar = false })
        using (var list = new ListBox { Bounds = new Rectangle(12, 12, 220, 350), IntegralHeight = false, BorderStyle = BorderStyle.None })
        using (var reader = new Panel { Bounds = new Rectangle(250, 12, 340, 350), AutoScroll = true })
        using (var answer = new RichTextBox { Bounds = new Rectangle(12, 12, 220, 350), BorderStyle = BorderStyle.None })
        {
            for (int i = 0; i < 50; i++) list.Items.Add("History entry " + i);
            reader.Controls.Add(new Label { Text = "Long history entry", Size = new Size(200, 3000) });
            answer.Text = String.Join("\r\n", new string('x', 300).ToCharArray());
            form.Controls.Add(list); form.Controls.Add(reader);
            DarkScrollbars.Attach(list); DarkScrollbars.Attach(reader); DarkScrollbars.Attach(answer);
            form.Show();
            Application.DoEvents();
            AssertDark(list, "history list");
            AssertDark(reader, "history reader");
            list.SelectedIndex = 49;
            list.TopIndex = 35;
            list.Refresh(); Application.DoEvents();
            if (list.TopIndex <= 0 || list.SelectedIndex != 49) throw new Exception("History scrolling/selection failed");
            AssertDark(list, "scrolled history list");
            list.TopIndex = 0;
            SendMessage(list.Handle, 0x020A, new IntPtr(-120 << 16), IntPtr.Zero);
            Application.DoEvents();
            if (list.TopIndex <= 0) throw new Exception("History mouse wheel failed");
            AssertDark(list, "mouse-wheel history list");
            SendMessage(list.Handle, 0x02A2, IntPtr.Zero, IntPtr.Zero);
            AssertDark(list, "history after pointer leaves scrollbar");
            reader.AutoScrollPosition = new Point(0, 800);
            reader.Refresh(); Application.DoEvents();
            if (reader.AutoScrollPosition.Y >= 0) throw new Exception("Reader scrolling failed");
            AssertDark(reader, "scrolled reader");
            reader.Height = 220; reader.Refresh(); Application.DoEvents();
            AssertDark(reader, "resized reader");
            form.Controls.Remove(list); form.Controls.Add(answer);
            answer.Refresh(); Application.DoEvents();
            AssertDark(answer, "Ask AI answer");
            answer.SelectionStart = answer.TextLength; answer.ScrollToCaret(); answer.Refresh(); Application.DoEvents();
            AssertDark(answer, "scrolled Ask AI answer");
            // Recreating handles must preserve the hook rather than leave a stale native window.
            list.BorderStyle = BorderStyle.FixedSingle;
            form.Controls.Remove(answer); form.Controls.Add(list);
            list.Refresh(); Application.DoEvents();
            AssertDark(list, "recreated history list");
            form.Close();
        }
        Console.WriteLine("PASS: dark native scroll tracks, 50-entry scrolling/selection, long reader, resize, Ask AI and handle recreation");
        return 0;
    }

    private static void AssertDark(Control control, string name)
    {
        if (SystemInformation.HighContrast) throw new Exception("Run theme checks outside High Contrast mode");
        var info = new Info { Size = Marshal.SizeOf(typeof(Info)), States = new uint[6] };
        if (!GetScrollBarInfo(control.Handle, -5, ref info) || (info.States[0] & 0x18000) != 0)
            throw new Exception(name + ": missing overflow scrollbar");
        Rect window; GetWindowRect(control.Handle, out window);
        IntPtr dc = GetWindowDC(control.Handle);
        try
        {
            // Track edge is outside arrows/thumb: verifies the actual nonclient surface,
            // not a bitmap of the owner-drawn history content.
            uint pixel = GetPixel(dc, info.Bounds.Left - window.Left + 1,
                info.Bounds.Top - window.Top + (info.Bounds.Bottom - info.Bounds.Top) / 2);
            if (pixel == 0xFFFFFFFF || (pixel & 255) > 100 || ((pixel >> 8) & 255) > 100 || ((pixel >> 16) & 255) > 100)
                throw new Exception(name + ": track is not dark (" + pixel + ")");
        }
        finally { ReleaseDC(control.Handle, dc); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Info
    {
        public int Size; public Rect Bounds; public int Arrow, Start, End, Reserved;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public uint[] States;
    }
    [DllImport("user32.dll")] private static extern bool GetScrollBarInfo(IntPtr window, int id, ref Info info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
