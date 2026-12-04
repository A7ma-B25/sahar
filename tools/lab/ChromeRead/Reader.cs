using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Sahar.Lab.ChromeRead;

/// <summary>What one read of a browser window gave. <see cref="Refused"/> = "ok" or the rule's code (then nothing else is filled).</summary>
public sealed record PageRead
{
    public string Refused { get; init; } = "ok";
    public string? Address { get; init; }
    public string? BarAddress { get; init; }
    public string PatternText { get; init; } = "";
    public string WalkText { get; init; } = "";
    public string Text { get; init; } = "";
    public List<PageLink> Links { get; init; } = [];
    /// <summary>The Document elements seen in the window, and the text/link elements in the page's one.</summary>
    public int Documents { get; init; }
    public int Nodes { get; init; }
    public bool? PasswordBefore { get; init; }
    public bool? PasswordAfter { get; init; }
    /// <summary>The steps' times, "doc=12 pattern=3 walk=40".</summary>
    public string Steps { get; init; } = "";
    public string Failed { get; init; } = "";
}

/// <summary>
/// Reads the page in a browser window by UI Automation, through the COM vtables (Native AOT, as in Engine/Glances/Uia.cs;
/// the slots are from UIAutomationCore.dll's own type library). Only property gets, FindFirst/FindAll and
/// TextRange.GetText: nothing is invoked, focused, selected or typed, and no event handler is registered.
/// </summary>
internal static unsafe partial class Reader
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    private static readonly Guid ClsidCUIAutomation8 = new("e22ad333-b25f-460c-83d0-0581107395c9");
    private static readonly Guid IidIUIAutomation2 = new("34723aff-0c9d-49d0-9896-7ab52df8cd8a");
    private static readonly Guid IidTextPattern = new("32eba289-3583-42c9-9c59-3b6d9a1e9b6a");
    private const uint CLSCTX_INPROC_SERVER = 1, COINIT_MULTITHREADED = 0;
    // IUIAutomation(2)
    private const int ElementFromHandle = 6, GetFocusedElement = 8, CreateCacheRequest = 20, CreatePropertyCondition = 23,
        CreateOrCondition = 28, PutConnectionTimeout = 61, PutTransactionTimeout = 63;
    // IUIAutomationElement
    private const int FindFirst = 5, FindAllBuildCache = 8, GetCurrentPropertyValue = 10, GetCachedPropertyValue = 12,
        GetCurrentPatternAs = 14, CurrentProcessId = 20, CurrentName = 23, CurrentIsPassword = 35, CachedControlType = 53,
        CachedName = 55, CachedIsOffscreen = 70, CachedBoundingRectangle = 75;
    private const int AddProperty = 3;                       // IUIAutomationCacheRequest
    private const int ArrayLength = 3, ArrayGetElement = 4;  // IUIAutomationElementArray
    private const int DocumentRange = 7, RangeGetText = 12;  // IUIAutomationTextPattern, IUIAutomationTextRange
    // Property, control type and pattern ids (UIAutomationClient.h)
    private const int PBoundingRectangle = 30001, PControlType = 30003, PName = 30005, PHasKeyboardFocus = 30008,
        PAutomationId = 30011, PClassName = 30012, PIsPassword = 30019, PIsOffscreen = 30022, PValue = 30045, PLegacyValue = 30093;
    private const int CEdit = 50004, CHyperlink = 50005, CText = 50020, CDocument = 50030, TextPatternId = 10014;
    private const int ScopeDescendants = 4;

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct Variant
    {
        [FieldOffset(0)] public ushort Vt;
        [FieldOffset(8)] public int Int;
        [FieldOffset(8)] public nint Ptr;
    }
    private const ushort VT_I4 = 3, VT_BSTR = 8, VT_BOOL = 11;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int L, T, R, B; }

    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint coinit);
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(Guid* clsid, nint outer, uint ctx, Guid* iid, void** obj);
    [LibraryImport("oleaut32.dll")] private static partial int VariantClear(Variant* v);

    private static void* _uia;
    private static readonly object Gate = new();

    /// <summary>Null = it could not read in time (a hung browser, no UI Automation): the caller says so, it never waits more.</summary>
    public static PageRead? Read(nint hwnd, IReadOnlyList<string> blocked)
    {
        var t = Task.Run(() => ReadOn(hwnd, blocked, Stopwatch.StartNew()));
        try { return t.Wait(Limit) ? t.Result : null; }
        catch (AggregateException) { return null; }
    }

    private static PageRead? ReadOn(nint hwnd, IReadOnlyList<string> blocked, Stopwatch clock)
    {
        if (!Monitor.TryEnter(Gate)) return null;   // one still waiting on a hung browser: no queue
        try
        {
            if (Win.IsHungAppWindow(hwnd)) return null;
            var (exe, cls, title) = (Win.Exe(hwnd), Win.Class(hwnd), Win.Title(hwnd));
            if (!Win.IsWindowVisible(hwnd) || Win.IsIconic(hwnd)) return new() { Refused = "hidden" };
            CoInitializeEx(0, COINIT_MULTITHREADED);
            if (_uia == null)
            {
                void* a;
                Guid clsid = ClsidCUIAutomation8, iid = IidIUIAutomation2;
                if (CoCreateInstance(&clsid, 0, CLSCTX_INPROC_SERVER, &iid, &a) < 0 || a == null) return null;
                _uia = a;
                ((delegate* unmanaged[Stdcall]<void*, uint, int>)Slot(a, PutConnectionTimeout))(a, 1000);
                ((delegate* unmanaged[Stdcall]<void*, uint, int>)Slot(a, PutTransactionTimeout))(a, 2000);   // the default is 20 s
            }
            // The rules first, before anything of the page is read (the address is not known yet: a stand-in).
            var before = FocusedIsPassword();
            if (before is null && clock.ElapsedMilliseconds > 800) return null;   // it waited and got no answer: hung, not a rule
            var verdict = PageRules.Refuse(exe, cls, title, null, "https://unknown.invalid/", before, blocked);
            if (verdict != "ok") return new() { Refused = verdict, PasswordBefore = before };
            var steps = new List<string>();
            long last = 0;
            void Step(string name) { steps.Add($"{name}={clock.ElapsedMilliseconds - last}"); last = clock.ElapsedMilliseconds; }

            void* root = null, doc = null;
            if (((delegate* unmanaged[Stdcall]<void*, nint, void**, int>)Slot(_uia, ElementFromHandle))(_uia, hwnd, &root) < 0 || root == null) return null;
            try
            {
                var uiaName = Name(root);
                verdict = PageRules.Refuse(exe, cls, title, uiaName, "https://unknown.invalid/", before, blocked);   // «Incognito» may be only here
                if (verdict != "ok") return new() { Refused = verdict, PasswordBefore = before };
                var bar = AddressBar(root);
                Step("bar");
                int documents = PickDocument(root, out doc);
                if (documents < 0) return null;
                Step("doc");
                var address = doc != null ? PageRules.Address(Text(doc, PValue) ?? Text(doc, PLegacyValue)) : null;
                if (doc == null)   // cold: the page's tree is not there yet
                    return new() { Failed = "no-document", Documents = documents, BarAddress = bar, PasswordBefore = before, Steps = string.Join(' ', steps) };
                verdict = PageRules.Refuse(exe, cls, title, uiaName, address, before, blocked);
                if (verdict != "ok") return new() { Refused = verdict, PasswordBefore = before };
                var byPattern = PageRules.Clean(PatternText(doc));
                Step("pattern");
                var (walk, links, nodes, focusedPassword) = Walk(doc);
                Step("walk");
                var byWalk = PageRules.Clean(walk);
                if (nodes < 0 && byPattern.Length == 0) return null;
                // Again after: a cold browser may not have told of its focused field the first time.
                var after = focusedPassword ? true : FocusedIsPassword();
                if (after != false) return new() { Refused = after == true ? "password-field" : "unsure", PasswordBefore = before, PasswordAfter = after };
                // He moved to another page or tab while she read: what she has may not pass the rules of the new one.
                var now = PageRules.Refuse(exe, cls, Win.Title(hwnd), Name(root), address, after, blocked);
                if (now != "ok") return new() { Refused = now, PasswordBefore = before, PasswordAfter = after };
                Step("after");
                return new()
                {
                    Address = address, BarAddress = bar, PatternText = byPattern, WalkText = byWalk,
                    Text = PageRules.Choose(byPattern, byWalk), Links = PageRules.Links(links), Documents = documents, Nodes = nodes,
                    PasswordBefore = before, PasswordAfter = after, Steps = string.Join(' ', steps),
                };
            }
            finally { Free(doc); Free(root); }
        }
        finally { Monitor.Exit(Gate); }
    }

    /// <summary>Whether the keyboard is in a password field, wherever it is; null = could not tell.</summary>
    private static bool? FocusedIsPassword()
    {
        void* e = null;
        if (((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(_uia, GetFocusedElement))(_uia, &e) < 0 || e == null) return null;
        try
        {
            int is_ = 0;
            return ((delegate* unmanaged[Stdcall]<void*, int*, int>)Slot(e, CurrentIsPassword))(e, &is_) < 0 ? null : is_ != 0;
        }
        finally { Free(e); }
    }

    private static string? AddressBar(void* root)
    {
        // Chrome and Edge name their bar's class, Firefox its id. (Not «the first edit box»: that may be the page's.)
        foreach (var (prop, value) in new[] { (PClassName, "OmniboxViewViews"), (PAutomationId, "urlbar-input") })
        {
            void* cond = Condition(prop, value), e = null;
            try
            {
                ((delegate* unmanaged[Stdcall]<void*, int, void*, void**, int>)Slot(root, FindFirst))(root, ScopeDescendants, cond, &e);
                if (e != null) return PageRules.Address(Text(e, PValue));
            }
            finally { Free(e); Free(cond); }
        }
        return null;
    }

    /// <summary>The biggest visible Document with a web address (the first of equals: an iframe comes after its page).</summary>
    private static int PickDocument(void* root, out void* doc)
    {
        doc = null;
        void* cond = Condition(PControlType, CDocument), cache = Cache(PBoundingRectangle, PIsOffscreen, PName, PValue, PLegacyValue), all = null;
        int count = 0;
        try
        {
            if (((delegate* unmanaged[Stdcall]<void*, int, void*, void*, void**, int>)Slot(root, FindAllBuildCache))(root, ScopeDescendants, cond, cache, &all) < 0) return -1;
            count = Length(all);
            long best = -1;
            for (int i = 0; i < count; i++)
            {
                void* e = Item(all, i);
                if (e == null) continue;
                Rect r;
                int off = 0;
                ((delegate* unmanaged[Stdcall]<void*, Rect*, int>)Slot(e, CachedBoundingRectangle))(e, &r);
                ((delegate* unmanaged[Stdcall]<void*, int*, int>)Slot(e, CachedIsOffscreen))(e, &off);
                long area = (long)(r.R - r.L) * (r.B - r.T);
                bool web = PageRules.Address(CachedText(e, PValue) ?? CachedText(e, PLegacyValue)) != null;
                if (off == 0 && web && area > best) { Free(doc); doc = e; best = area; }
                else Free(e);
            }
        }
        finally { Free(all); Free(cache); Free(cond); }
        return count;
    }

    private static string? PatternText(void* doc)
    {
        void* pattern = null, range = null;
        Guid iid = IidTextPattern;
        try
        {
            if (((delegate* unmanaged[Stdcall]<void*, int, Guid*, void**, int>)Slot(doc, GetCurrentPatternAs))(doc, TextPatternId, &iid, &pattern) < 0 || pattern == null) return null;
            if (((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(pattern, DocumentRange))(pattern, &range) < 0 || range == null) return null;
            nint s = 0;
            if (((delegate* unmanaged[Stdcall]<void*, int, nint*, int>)Slot(range, RangeGetText))(range, PageRules.MaxChars * 2, &s) < 0) return null;
            return Bstr(s);
        }
        finally { Free(range); Free(pattern); }
    }

    /// <summary>One cross-process call: every text, link and edit element of the page with its cached properties.</summary>
    private static (string Text, List<(string?, string?)> Links, int Nodes, bool FocusedPassword) Walk(void* doc)
    {
        var links = new List<(string?, string?)>();
        var b = new System.Text.StringBuilder();
        bool password = false;
        void* c1 = Condition(PControlType, CText), c2 = Condition(PControlType, CHyperlink), c3 = Condition(PControlType, CEdit);
        void* c12 = Or(c1, c2), c = Or(c12, c3), cache = Cache(PControlType, PName, PValue, PLegacyValue, PIsPassword, PHasKeyboardFocus), all = null;
        try
        {
            if (((delegate* unmanaged[Stdcall]<void*, int, void*, void*, void**, int>)Slot(doc, FindAllBuildCache))(doc, ScopeDescendants, c, cache, &all) < 0) return ("", links, -1, false);
            int n = Length(all);
            for (int i = 0; i < n && b.Length < PageRules.MaxChars * 2; i++)
            {
                void* e = Item(all, i);
                if (e == null) continue;
                int type = 0;
                ((delegate* unmanaged[Stdcall]<void*, int*, int>)Slot(e, CachedControlType))(e, &type);
                if (type == CText) b.Append(CachedName_(e)).Append('\n');
                else if (type == CHyperlink && links.Count < PageRules.MaxLinks * 2) links.Add((CachedName_(e), CachedText(e, PValue) ?? CachedText(e, PLegacyValue)));
                else if (type == CEdit) password |= CachedBool(e, PIsPassword) && CachedBool(e, PHasKeyboardFocus);   // never what he typed
                Free(e);
            }
            return (b.ToString(), links, n, password);
        }
        finally { Free(all); Free(cache); Free(c); Free(c12); Free(c3); Free(c2); Free(c1); }
    }

    // ---- the COM plumbing
    private static void* Slot(void* obj, int index) => (*(void***)obj)[index];

    private static void Free(void* obj)
    {
        if (obj != null) ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(obj, 2))(obj);
    }

    private static void* Condition(int property, int value) => Condition(property, new Variant { Vt = VT_I4, Int = value });

    private static void* Condition(int property, string value)
    {
        var v = new Variant { Vt = VT_BSTR, Ptr = Marshal.StringToBSTR(value) };
        try { return Condition(property, v); }
        finally { VariantClear(&v); }
    }

    private static void* Condition(int property, Variant v)
    {
        void* c = null;
        int hr = ((delegate* unmanaged[Stdcall]<void*, int, Variant, void**, int>)Slot(_uia, CreatePropertyCondition))(_uia, property, v, &c);
        return hr < 0 || c == null ? throw new COMException("condition", hr) : c;
    }

    private static void* Or(void* a, void* b)
    {
        void* c = null;
        int hr = ((delegate* unmanaged[Stdcall]<void*, void*, void*, void**, int>)Slot(_uia, CreateOrCondition))(_uia, a, b, &c);
        return hr < 0 || c == null ? throw new COMException("or", hr) : c;
    }

    private static void* Cache(params ReadOnlySpan<int> properties)
    {
        void* c = null;
        int hr = ((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(_uia, CreateCacheRequest))(_uia, &c);
        if (hr < 0 || c == null) throw new COMException("cache", hr);
        foreach (var p in properties) ((delegate* unmanaged[Stdcall]<void*, int, int>)Slot(c, AddProperty))(c, p);
        return c;
    }

    private static int Length(void* array)
    {
        int n = 0;
        if (array != null) ((delegate* unmanaged[Stdcall]<void*, int*, int>)Slot(array, ArrayLength))(array, &n);
        return n;
    }

    private static void* Item(void* array, int i)
    {
        void* e = null;
        ((delegate* unmanaged[Stdcall]<void*, int, void**, int>)Slot(array, ArrayGetElement))(array, i, &e);
        return e;
    }

    private static string? Bstr(nint s)
    {
        if (s == 0) return null;
        try { return Marshal.PtrToStringBSTR(s); }
        finally { Marshal.FreeBSTR(s); }
    }

    private static string? Name(void* e)
    {
        nint s = 0;
        return ((delegate* unmanaged[Stdcall]<void*, nint*, int>)Slot(e, CurrentName))(e, &s) < 0 ? null : Bstr(s);
    }

    private static string? CachedName_(void* e)
    {
        nint s = 0;
        return ((delegate* unmanaged[Stdcall]<void*, nint*, int>)Slot(e, CachedName))(e, &s) < 0 ? null : Bstr(s);
    }

    private static string? Text(void* e, int property) => Text(e, property, GetCurrentPropertyValue);
    private static string? CachedText(void* e, int property) => Text(e, property, GetCachedPropertyValue);

    private static string? Text(void* e, int property, int slot)
    {
        Variant v = default;
        try
        {
            if (((delegate* unmanaged[Stdcall]<void*, int, Variant*, int>)Slot(e, slot))(e, property, &v) < 0 || v.Vt != VT_BSTR || v.Ptr == 0) return null;
            var s = Marshal.PtrToStringBSTR(v.Ptr);
            return s.Length == 0 ? null : s;
        }
        finally { VariantClear(&v); }
    }

    private static bool CachedBool(void* e, int property)
    {
        Variant v = default;
        try { return ((delegate* unmanaged[Stdcall]<void*, int, Variant*, int>)Slot(e, GetCachedPropertyValue))(e, property, &v) >= 0 && v.Vt == VT_BOOL && (short)v.Int != 0; }
        finally { VariantClear(&v); }
    }
}

/// <summary>The few window facts the rules need.</summary>
internal static unsafe partial class Win
{
    [LibraryImport("user32.dll")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsHungAppWindow(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsIconic(nint h);
    [LibraryImport("user32.dll")] public static partial uint GetWindowThreadProcessId(nint h, uint* pid);
    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")] private static partial int GetClassName(nint h, char* s, int n);
    [LibraryImport("user32.dll", EntryPoint = "InternalGetWindowText")] private static partial int GetWindowText(nint h, char* s, int n);
    [LibraryImport("user32.dll")] private static partial int EnumWindows(delegate* unmanaged<nint, nint, int> f, nint p);
    [LibraryImport("user32.dll")] public static partial int GetWindowRect(nint h, int* ltrb);
    [LibraryImport("kernel32.dll")] public static partial nint OpenProcess(uint access, int inherit, uint pid);
    [LibraryImport("kernel32.dll")] public static partial int CloseHandle(nint h);
    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")] private static partial int QueryFullProcessImageName(nint p, uint flags, char* s, uint* n);

    public static uint Pid(nint h) { uint pid = 0; GetWindowThreadProcessId(h, &pid); return pid; }

    public static string Class(nint h) { var b = stackalloc char[256]; return new(b, 0, GetClassName(h, b, 256)); }

    /// <summary>InternalGetWindowText: no message to the window, so a hung browser cannot hold it.</summary>
    public static string Title(nint h) { var b = stackalloc char[1024]; return new(b, 0, GetWindowText(h, b, 1024)); }

    public static string Exe(nint h)
    {
        var p = OpenProcess(0x1000, 0, Pid(h));   // PROCESS_QUERY_LIMITED_INFORMATION
        if (p == 0) return "";
        try
        {
            var b = stackalloc char[1024];
            uint n = 1024;
            return QueryFullProcessImageName(p, 0, b, &n) != 0 ? new(b, 0, (int)n) : "";
        }
        finally { CloseHandle(p); }
    }

    private static readonly List<nint> Found = [];
    [UnmanagedCallersOnly] private static int OnWindow(nint h, nint p) { Found.Add(h); return 1; }

    /// <summary>The visible top windows, front first.</summary>
    public static List<nint> Tops()
    {
        Found.Clear();
        EnumWindows(&OnWindow, 0);
        return [.. Found.Where(IsWindowVisible)];
    }
}
