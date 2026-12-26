using System.Runtime.InteropServices;

namespace ZyrenHub.App;

internal sealed class TrayIcon : IDisposable
{
    private const uint Callback = 0x8001;
    private readonly nint _window;
    private readonly Action _open, _exit;
    private readonly Action<int> _hotkey;
    private readonly SubclassProc _proc; // referencja chroni delegata przed GC
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    public bool Added { get; private set; }

    public TrayIcon(nint window, Action open, Action exit, Action<int> hotkey)
    {
        (_window, _open, _exit, _hotkey) = (window, open, exit, hotkey);
        _proc = WindowProc;
        SetWindowSubclass(window, _proc, 1, 0);
        Add();
    }

    private Data Info() => new()
    {
        Size = Marshal.SizeOf<Data>(), Window = _window, Id = 1,
        Flags = 1 | 2 | 4, CallbackMessage = Callback, Icon = LoadIcon(GetModuleHandle(null), 32512),
        Tip = "Zyren Hub", Info = "", InfoTitle = ""
    };

    private void Add() { var data = Info(); Added = Shell_NotifyIcon(0, ref data); }

    private nint WindowProc(nint window, uint message, nint w, nint l, nuint id, nuint refData)
    {
        if (message == _taskbarCreated) Add(); // po restarcie Eksploratora
        if (message == 0x312) { _hotkey((int)w); return 0; }
        if (message == Callback)
        {
            var mouse = (int)l;
            if (mouse == 0x202) _open();
            if (mouse == 0x205) Menu();
            return 0;
        }
        return DefSubclassProc(window, message, w, l);
    }

    private void Menu()
    {
        var menu = CreatePopupMenu();
        AppendMenu(menu, 0, 1, "Otwórz Zyren Hub");
        AppendMenu(menu, 0, 2, "Zakończ");
        GetCursorPos(out var p);
        SetForegroundWindow(_window);
        var chosen = TrackPopupMenu(menu, 0x100, p.X, p.Y, 0, _window, 0);
        DestroyMenu(menu);
        if (chosen == 1) _open();
        if (chosen == 2) _exit();
    }

    public bool SetHotkey(int id, uint modifiers, uint key) => RegisterHotKey(_window, id, modifiers | 0x4000, key);

    public void ClearHotkeys() { for (var id = 1; id <= 9; id++) UnregisterHotKey(_window, id); }

    public void Notify(string title, string text)
    {
        var data = Info();
        data.Flags = 0x10;
        data.InfoTitle = title[..Math.Min(title.Length, 63)];
        data.Info = text[..Math.Min(text.Length, 255)];
        Shell_NotifyIcon(1, ref data);
    }

    public void Dispose()
    {
        ClearHotkeys();
        var data = Info();
        Shell_NotifyIcon(2, ref data);
        RemoveWindowSubclass(_window, _proc, 1);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Data
    {
        public int Size; public nint Window; public uint Id, Flags, CallbackMessage; public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags; public Guid Guid; public nint BalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    private delegate nint SubclassProc(nint window, uint message, nint w, nint l, nuint id, nuint refData);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")] private static extern bool Shell_NotifyIcon(uint action, ref Data data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint window, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint window, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", EntryPoint = "LoadIconW")] private static extern nint LoadIcon(nint instance, nint name);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(nint menu, uint flags, nuint id, string text);
    [DllImport("user32.dll")] private static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint window, nint rect);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
}
