using System;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace SpeechRestruct
{
    internal sealed class WindowsInput : IDisposable
    {
        private const int ControlLeft = 0xA2, ControlRight = 0xA3, WinLeft = 0x5B, WinRight = 0x5C;
        private const int Escape = 0x1B, Z = 0x5A;
        private readonly Hook handler;
        private IntPtr hook;
        private int swallowedWin;
        private bool leftCtrl, rightCtrl, leftWin, rightWin;
        private bool chord;
        private bool swallowedEscape, swallowedZ;
        public bool CanCancel, CanPaste;
        public event Action<string, FocusTarget> Command;

        public WindowsInput()
        {
            handler = OnKey;
            hook = SetWindowsHookEx(13, handler, GetModuleHandle(null), 0);
        }

        public bool Available { get { return hook != IntPtr.Zero; } }

        private IntPtr OnKey(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && (Marshal.ReadInt32(data, 8) & 0x10) == 0)
            {
                int key = Marshal.ReadInt32(data);
                int kind = message.ToInt32();
                bool down = kind == 0x100 || kind == 0x104;
                bool up = kind == 0x101 || kind == 0x105;
                if (key == ControlLeft) leftCtrl = down;
                if (key == ControlRight) rightCtrl = down;
                if (key == WinLeft) leftWin = down;
                if (key == WinRight) rightWin = down;
                bool held = (leftCtrl || rightCtrl) && (leftWin || rightWin);
                if (held && !chord && down && (key == WinLeft || key == WinRight || key == ControlLeft || key == ControlRight))
                {
                    chord = true;
                    if (key == WinLeft || key == WinRight) swallowedWin = key;
                    Raise("down", FocusTarget.Current());
                }
                if (!held && chord)
                {
                    chord = false;
                    Raise("up", null);
                }
                if (swallowedWin != 0 && key == swallowedWin)
                {
                    if (up) swallowedWin = 0;
                    return new IntPtr(1);
                }
                if (key == Escape && (swallowedEscape || (down && CanCancel)))
                {
                    if (down && !swallowedEscape) Raise("cancel", null);
                    swallowedEscape = down;
                    return new IntPtr(1);
                }
                if (key == Z && (swallowedZ || (down && CanPaste && Down(0x12) && Down(0x10) && !Down(0x11))))
                {
                    if (down && !swallowedZ) Raise("paste", FocusTarget.Current());
                    swallowedZ = down;
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(hook, code, message, data);
        }

        private void Raise(string command, FocusTarget target)
        {
            if (Command != null) Command(command, target);
        }

        private static bool Down(int key) { return GetAsyncKeyState(key) < 0; }
        public static bool ModifiersDown { get { return Down(0x11) || Down(0x12) || Down(0x10) || Down(WinLeft) || Down(WinRight); } }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input { public uint Type; public InputData Data; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputData
        {
            [FieldOffset(0)] public KeyboardInput Keyboard;
            [FieldOffset(0)] public MouseInput Padding;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput { public ushort Key, Scan; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }

        public static bool Paste()
        {
            var keys = new[] { Key(0x11, false), Key(0x56, false), Key(0x56, true), Key(0x11, true) };
            return SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(Input))) == keys.Length;
        }

        private static Input Key(ushort key, bool up)
        {
            return new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = key, Flags = up ? 2u : 0 } } };
        }

        [return: MarshalAs(UnmanagedType.Bool)]
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int id, Hook proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        private delegate IntPtr Hook(int code, IntPtr message, IntPtr data);
    }

    internal sealed class FocusTarget
    {
        private IntPtr window, control;
        private uint process;
        private int providerProcess;
        private int[] automationId;
        private bool nativeEdit;

        public static FocusTarget Current()
        {
            IntPtr window = GetForegroundWindow();
            uint process;
            uint thread = GetWindowThreadProcessId(window, out process);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf(typeof(GuiThreadInfo)) };
            return window != IntPtr.Zero && GetGUIThreadInfo(thread, ref info) && info.Focus != IntPtr.Zero
                ? new FocusTarget { window = window, control = info.Focus, process = process } : null;
        }

        public bool CaptureField()
        {
            if (!SameWindow()) return false;
            if (IsNativeEdit())
            {
                nativeEdit = true;
                return SameWindow();
            }
            try
            {
                var field = AutomationElement.FocusedElement;
                if (!IsTextDestination(field)) return false;
                providerProcess = field.Current.ProcessId;
                automationId = field.GetRuntimeId();
                return automationId != null && SameWindow();
            }
            catch (InvalidOperationException) { return false; }
            catch (COMException) { return false; }
        }

        public bool CanInsert()
        {
            if (nativeEdit) return SameWindow() && IsNativeEdit();
            if (automationId == null || !SameWindow()) return false;
            try
            {
                var field = AutomationElement.FocusedElement;
                return IsTextDestination(field) && field.Current.ProcessId == providerProcess &&
                    Automation.Compare(automationId, field.GetRuntimeId()) && SameWindow();
            }
            catch (InvalidOperationException) { return false; }
            catch (COMException) { return false; }
        }

        public bool SupportsDirectInsertion { get { return nativeEdit; } }

        public bool TryInsertDirect(string text)
        {
            if (!nativeEdit || !CanInsert()) return false;
            IntPtr result;
            // EM_REPLACESEL can insert at the caret without emitting any shortcut keys.
            return SendMessageTimeout(control, 0x00C2, new IntPtr(1), text, 0x0003, 250, out result) != IntPtr.Zero;
        }

        private static bool IsTextDestination(AutomationElement field)
        {
            if (field == null || field.Current.IsPassword || !field.Current.IsEnabled) return false;
            object pattern;
            var type = field.Current.ControlType;
            if (type == ControlType.Edit && field.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                return !((ValuePattern)pattern).Current.IsReadOnly;
            if (type != ControlType.Edit && type != ControlType.Document) return false;
            if (!field.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return type == ControlType.Edit;
            var readOnly = ((TextPattern)pattern).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
            return !(readOnly is bool) || !(bool)readOnly;
        }

        private bool IsNativeEdit()
        {
            var name = new System.Text.StringBuilder(128);
            if (GetClassName(control, name, name.Capacity) == 0) return false;
            string className = name.ToString();
            if (!className.Equals("Edit", StringComparison.OrdinalIgnoreCase) &&
                !className.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) &&
                !className.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase)) return false;
            const int readOnlyOrPassword = 0x800 | 0x20;
            return (GetWindowLong(control, -16) & readOnlyOrPassword) == 0;
        }

        private bool SameWindow()
        {
            var current = Current();
            return current != null && current.window == window && current.control == control && current.process == process;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public int Size, Flags;
            public IntPtr Active, Focus, Capture, Menu, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int capacity);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, string text,
            uint flags, uint timeout, out IntPtr result);
    }
}
