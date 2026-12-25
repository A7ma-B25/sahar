using System.Diagnostics;
using System.Runtime.InteropServices;
using Sahar.Core.Find;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Senses;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Glances;

/// <summary>
/// 0.32.1 his Chrome (spec §6): reads the page in a Chrome window the way a screen reader does, by UI Automation through
/// the COM vtables (Native AOT, as in <see cref="Uia"/>; the slots are from UIAutomationCore.dll's own type library, as
/// probe 2 used them on <c>lab/0321-chrome</c>). Only property gets, FindFirst/FindAll and TextRange.GetText: nothing is
/// invoked, focused, selected or typed, and no event handler is registered. <see cref="ChromeRules"/> before and after the
/// read; a refusal returns no text at all. One read at a time, on the same gate as her eyes' password check.
/// </summary>
internal static unsafe partial class UiaPage
{
    private static readonly TimeSpan Cold = TimeSpan.FromSeconds(1);   // probe 2: Chrome builds its tree on the first ask

    private static readonly Guid ClsidCUIAutomation8 = new("e22ad333-b25f-460c-83d0-0581107395c9");
    private static readonly Guid IidIUIAutomation2 = new("34723aff-0c9d-49d0-9896-7ab52df8cd8a");
    private static readonly Guid IidTextPattern = new("32eba289-3583-42c9-9c59-3b6d9a1e9b6a");
    private const uint CLSCTX_INPROC_SERVER = 1, COINIT_MULTITHREADED = 0;
    // IUIAutomation(2)
    private const int ElementFromHandle = 6, CreateCacheRequest = 20, RawViewCondition = 17, CreatePropertyCondition = 23,
        CreatePropertyConditionEx = 24, CreateOrCondition = 28, PutConnectionTimeout = 61, PutTransactionTimeout = 63;
    // IUIAutomationElement
    private const int FindFirst = 5, FindAll = 6, FindAllBuildCache = 8, BuildUpdatedCache = 9, GetCachedChildren = 19,
        GetCurrentPropertyValue = 10, GetCachedPropertyValue = 12, GetCurrentPatternAs = 14, CurrentName = 23,
        CachedControlType = 53, CachedName = 55, CachedIsOffscreen = 70, CachedBoundingRectangle = 75;
    private const int AddProperty = 3, PutTreeScope = 7, PutTreeFilter = 9;   // IUIAutomationCacheRequest
    private const int ArrayLength = 3, ArrayGetElement = 4;  // IUIAutomationElementArray
    private const int DocumentRange = 7, RangeGetText = 12;  // IUIAutomationTextPattern, IUIAutomationTextRange
    // Property, control type and pattern ids (UIAutomationClient.h)
    private const int PBoundingRectangle = 30001, PControlType = 30003, PName = 30005, PIsPassword = 30019, PIsOffscreen = 30022,
        PClassName = 30012, PValue = 30045, PLegacyValue = 30093;
    private const int CEdit = 50004, CHyperlink = 50005, CImage = 50006, CScrollBar = 50014, CDocument = 50030, CTitleBar = 50037, TextPatternId = 10014;
    private const int ScopeChildren = 2, ScopeDescendants = 4, ScopeSubtree = 7;
    private const uint ConnectLimit = 1000, CallLimit = 2000;   // ms; the default is 20 s

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct Variant
    {
        [FieldOffset(0)] public ushort Vt;
        [FieldOffset(8)] public int Int;
        [FieldOffset(8)] public nint Ptr;
    }
    private const ushort VT_I4 = 3, VT_BSTR = 8, VT_BOOL = 11;

    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint coinit);
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(Guid* clsid, nint outer, uint ctx, Guid* iid, void** obj);
    [LibraryImport("oleaut32.dll")] private static partial int VariantClear(Variant* v);
    [LibraryImport("user32.dll")] private static partial int IsHungAppWindow(nint hwnd);
    [LibraryImport("user32.dll", EntryPoint = "InternalGetWindowText")] private static partial int InternalGetWindowText(nint hwnd, char* text, int max);

    private static void* _uia;
    private static ReadClock _clock = new(TimeSpan.Zero);   // of the read that holds the gate

    /// <summary>UI Automation for one read, on <paramref name="clock"/> (null = there is none). Under the gate, on a pool thread.</summary>
    internal static void* Automation(ReadClock clock)
    {
        _clock = clock;
        CoInitializeEx(0, COINIT_MULTITHREADED);   // a pool thread: MTA (S_FALSE when already so)
        if (_uia != null) return _uia;
        void* a;
        Guid clsid = ClsidCUIAutomation8, iid = IidIUIAutomation2;
        return CoCreateInstance(&clsid, 0, CLSCTX_INPROC_SERVER, &iid, &a) < 0 ? null : _uia = a;
    }

    /// <summary>24/12: before every request to the other program: it gets what is left of this read's time; over = the read ends here
    /// (<see cref="TimeoutException"/>) and lets go of the gate. It used to go on after nobody waited for it, and held the next check off.</summary>
    internal static void InTime()
    {
        uint ms = _clock.Next(CallLimit);
        ((delegate* unmanaged[Stdcall]<void*, uint, int>)Slot(_uia, PutConnectionTimeout))(_uia, Math.Min(ms, ConnectLimit));
        ((delegate* unmanaged[Stdcall]<void*, uint, int>)Slot(_uia, PutTransactionTimeout))(_uia, ms);
    }

    private static readonly IReadOnlyList<SearchHit> NoHits = [];

    // Words of the browser's own private-window marks (its profile button, its menu): English and Arabic.
    private static readonly string[] PrivateWords = ["Incognito", "InPrivate", "Private browsing", "Private window", "متخفي", "التصفح الخاص", "نافذة خاصة"];

    /// <summary>The top Chrome window in z-order (Sahar's chat is in front when he types), or 0.</summary>
    internal static nint TopChrome() => TopChrome(out _, all: false);

    /// <summary><paramref name="count"/>: how many such windows there are (with <paramref name="all"/>; else stops at the first).</summary>
    private static nint TopChrome(out int count, bool all)
    {
        int guard = 0;
        nint top = 0;
        count = 0;
        for (nint h = Native.GetTopWindow(0); h != 0 && guard++ < 4096; h = Native.GetWindow(h, 2 /* GW_HWNDNEXT */))
        {
            int cloaked = 0;
            if (Native.IsWindowVisible(h) == 0 || Native.IsIconic(h) != 0 || Native.GetWindow(h, 4 /* GW_OWNER */) != 0
                || (Native.DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, &cloaked, 4) == 0 && cloaked != 0)) continue;
            if (Native.ClassName(h) == "Chrome_WidgetWin_1" && Title(h).Length > 0 && PrivacyLists.ExeName(Native.WindowProcessPath(h)) == "chrome")
            {
                count++;
                if (top == 0) top = h;
                if (!all) break;
            }
        }
        return top;
    }

    /// <summary>
    /// One read of the page in <paramref name="hwnd"/>, within <paramref name="limit"/>. Page.Code: ok, a rule's refusal as
    /// <see cref="ChromeRules.Code"/> gives it (no text), no-chrome (no such window), nothing (no page in it), time (a hung browser, no UI Automation, too slow). The
    /// results are the page's links as <see cref="ChromeText.Results"/> takes them (a search page's results).
    /// </summary>
    internal static (ChromePage Page, IReadOnlyList<SearchHit> Results) Read(nint hwnd, TimeSpan limit, IReadOnlyList<string> blocked)
    {
        if (hwnd == 0 || Native.IsWindow(hwnd) == 0) return (No(FindCode.NoChrome), NoHits);
        var clock = Stopwatch.StartNew();
        var time = new ReadClock(limit);
        var seen = new int[6];   // reads, failed reads, and in the last read: documents, off screen, with a web address, the biggest's address kind
        var t = Task.Run(() =>
        {
            var r = ReadOn(hwnd, time, blocked, seen);
            // Cold (no page yet, or a call failed while Chrome builds its tree) or the lock busy: again while one more fits.
            while (ChromeRules.ReadAgain(r?.Page.Code, clock.Elapsed, limit) && Native.IsWindow(hwnd) != 0)
            {
                Thread.Sleep(Cold);
                r = ReadOn(hwnd, time, blocked, seen);
            }
            return r;
        });
        (ChromePage Page, IReadOnlyList<SearchHit> Results) got;
        try { got = t.Wait(limit) && t.Result is { } r ? r : (No(FindCode.Time), NoHits); }
        catch (AggregateException) { got = (No(FindCode.Time), NoHits); }
        // UI find round 5: which step found nothing, in counts (a page that never showed a document, one off screen, no address)
        if (got.Page.Code != FindCode.Ok)
        {
            TopChrome(out int windows, all: true);
            Log.Write(ChromeRules.MissLine(got.Page.Code, windows, seen[0], seen[1], seen[2], seen[3], seen[4], AddrKinds[seen[5]], clock.ElapsedMilliseconds));
        }
        return got;
    }

    private static ChromePage No(string code) => new(code, "", "", "");

    /// <summary><c>seen[5]</c>: the index here of the biggest document's address kind (ChromeRules.AddrKind).</summary>
    private static readonly string[] AddrKinds = ["none", "web", "chrome", "about", "other"];

    /// <summary>One read, counted in <paramref name="seen"/> (see <see cref="Read"/>).</summary>
    private static (ChromePage Page, IReadOnlyList<SearchHit> Results)? ReadOn(nint hwnd, ReadClock clock, IReadOnlyList<string> blocked, int[] seen)
    {
        seen[0]++;
        var r = ReadOnce(hwnd, clock, blocked, seen);
        if (r is null) seen[1]++;
        return r;
    }

    /// <summary>Null = it could not read (hung, no UI Automation, a call failed).</summary>
    private static (ChromePage Page, IReadOnlyList<SearchHit> Results)? ReadOnce(nint hwnd, ReadClock clock, IReadOnlyList<string> blocked, int[] seen)
    {
        if (IsHungAppWindow(hwnd) != 0) return null;
        var facts = EyeFacts.Read(hwnd, locked: false);   // before the gate: it may ask Uia for the focused field
        if (PrivacyLists.ExeName(facts.Exe) != "chrome") return (No(FindCode.NoChrome), NoHits);
        if (!Monitor.TryEnter(Uia.Gate)) return null;   // one still waiting on a hung app: no queue
        try
        {
            void* root = Root(hwnd, clock), doc = null;
            if (root == null) return null;
            try
            {
                if (!PickDocument(root, out doc, seen)) return null;
                if (doc == null) return (No(FindCode.Nothing), NoHits);   // cold, or a tab with no page
                // The rules first, before a word of the page is read.
                var url = Text(doc, PValue) ?? Text(doc, PLegacyValue);
                var incognito = Private(root, doc);
                if (ChromeRules.Check(facts, HasPassword(doc), url, Name(root) ?? "", blocked, incognito) is var why && why != ChromeRules.Ok)
                    return (No(ChromeRules.Code(why)), NoHits);
                var byPattern = ChromeText.Clean(PatternText(doc));
                var (walk, links, password) = Walk(doc);
                // Again after: a cold browser may not have told of its password box the first time, and he may have moved on.
                var now = Text(doc, PValue) ?? Text(doc, PLegacyValue);
                var anyPassword = password == false ? HasPassword(doc) : password;
                var after = ChromeRules.Check(facts with { Title = Title(hwnd) }, anyPassword, now, Name(root) ?? "", blocked, incognito);
                if (after == ChromeRules.Ok && !ChromeRules.Same(url, now)) after = ChromeRules.Changed;
                if (after != ChromeRules.Ok) return (No(ChromeRules.Code(after)), NoHits);
                var page = new ChromePage(FindCode.Ok, Name(doc) ?? "", url!, ChromeText.Choose(byPattern, ChromeText.Clean(walk)));
                return (page, ChromeText.Results(links));
            }
            finally { Free(doc); Free(root); }
        }
        finally { Monitor.Exit(Uia.Gate); }
    }

    /// <summary>The window's element (null = no UI Automation, or it does not answer). Under the gate, on a pool thread.</summary>
    private static void* Root(nint hwnd, ReadClock clock)
    {
        if (Automation(clock) == null) return null;
        void* root = null;
        InTime();
        return ((delegate* unmanaged[Stdcall]<void*, nint, void**, int>)Slot(_uia, ElementFromHandle))(_uia, hwnd, &root) < 0 ? null : root;
    }

    /// <summary>
    /// 24/12: what a Chromium browser calls its own window for a screen reader: «page - Google Chrome (Incognito)», «(التصفح المتخفي)»,
    /// «(InPrivate)». The title says nothing of it (Chrome 159); this frame is the window's direct child, so the page is not
    /// walked. For <see cref="EyeRules"/> only, never kept or logged. Null = it could not be read (cold for the whole limit, or hung).
    /// </summary>
    internal static string? Frame(nint hwnd, bool known, TimeSpan limit)
    {
        var clock = new ReadClock(limit);
        var t = Task.Run(() =>
        {
            string? names;
            while ((names = FrameOnce(hwnd, known, clock)) is null && !clock.Over) Thread.Sleep(150);   // the first ask makes it build its tree
            return names;
        });
        try { return t.Wait(limit) ? t.Result : null; }
        catch (AggregateException) { return null; }
    }

    /// <param name="known">Chrome or Edge: only its own frame's word counts (another child alone = not built yet). Another
    /// Chromium may name its frame differently: then every named child counts.</param>
    private static string? FrameOnce(nint hwnd, bool known, ReadClock clock)
    {
        if (IsHungAppWindow(hwnd) != 0 || !Monitor.TryEnter(Uia.Gate, Uia.Wait)) return null;
        void* root = null, any = null, cache = null, all = null;
        try
        {
            root = Root(hwnd, clock);
            if (root == null) return null;
            ((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(_uia, RawViewCondition))(_uia, &any);
            cache = Cache(PName, PClassName);
            InTime();
            if (((delegate* unmanaged[Stdcall]<void*, int, void*, void*, void**, int>)Slot(root, FindAllBuildCache))(root, ScopeChildren, any, cache, &all) < 0) return null;
            string names = "";
            for (int i = 0, n = Length(all); i < n; i++)
            {
                void* e = Item(all, i);
                if (e == null) continue;
                if (!known || CachedText(e, PClassName) == "BrowserRootView") names += CachedName_(e) + "\n";
                Free(e);
            }
            return names.Trim().Length == 0 ? null : names;
        }
        finally { Free(all); Free(cache); Free(any); Free(root); Monitor.Exit(Uia.Gate); }
    }

    /// <summary>
    /// 24/12 «شو عالشاشة؟»: the words on show in his window, for her local brain beside the picture: never its title, an edit box or
    /// what is written in one. In a browser the page alone (not his other tabs), under the page rules before and after the read;
    /// a password box anywhere = no words. <c>Why</c>: what the page's rules say (<see cref="ChromeRules.Picture"/>: whether the picture
    /// goes). Not read within <paramref name="limit"/> = «unsure» and "". An online look or a glance of her own: the rules alone, no
    /// word is read; online a page still cold is asked again while the time lasts (without its address there is no look; a glance comes again anyway).
    /// </summary>
    internal static (string Why, string Text) Words(nint hwnd, WindowFacts facts, TimeSpan limit, IReadOnlyList<string> blocked, EyeLook look)
    {
        bool words = look == EyeLook.Asked;
        var clock = new ReadClock(limit);
        var t = Task.Run(() =>
        {
            var r = WordsOnce(hwnd, facts, clock, blocked, words);
            while (look == EyeLook.Online && r.Why == "unsure" && !clock.Over)
            {
                Thread.Sleep(150);
                r = WordsOnce(hwnd, facts, clock, blocked, words);
            }
            return r;
        });
        try { return t.Wait(limit) ? t.Result : ("unsure", ""); }
        catch (AggregateException) { return ("unsure", ""); }
    }

    private static (string Why, string Text) WordsOnce(nint hwnd, WindowFacts facts, ReadClock clock, IReadOnlyList<string> blocked, bool words)
    {
        if (IsHungAppWindow(hwnd) != 0 || !Monitor.TryEnter(Uia.Gate, Uia.Wait)) return ("unsure", "");
        void* root = null, doc = null;
        try
        {
            root = Root(hwnd, clock);
            if (root == null) return ("unsure", "");
            if (!EyeRules.IsBrowser(PrivacyLists.ExeName(facts.Exe)))
            {
                if (!words) return (ChromeRules.Box(HasPassword(root)), "");   // online: no picture of a box he only is not in
                return (ChromeRules.Ok, Walk(root, shown: true, Title(hwnd)) is { Password: false } w ? w.Text : "");
            }
            var pages = new List<(string Url, long Area)>();
            if (!PickDocument(root, out doc, new int[6], pages) || doc == null) return ("unsure", "");   // cold, or a tab with no web page
            var url = Address();
            var why = ChromeRules.Shown(facts, pages, blocked);   // both halves of a split window: the picture takes the whole of it
            if (why == ChromeRules.Ok) why = Rules(false);   // the address first: the search for a password box reads the whole page, and its time may end there
            if (why == ChromeRules.Ok) why = Rules(HasPassword(!words && ChromeRules.Split(pages) ? root : doc));   // no words wanted: a box in the other half of a split window counts too
            if (why != ChromeRules.Ok || !words) return (why, "");
            var (text, _, password) = Walk(doc, shown: true, Title(hwnd));
            why = Rules(password);
            return (why, why == ChromeRules.Ok && ChromeRules.Same(url, Address()) ? text : "");
        }
        finally
        {
            Free(doc);
            Free(root);
            Monitor.Exit(Uia.Gate);
        }

        string? Address() => Text(doc, PValue) ?? Text(doc, PLegacyValue);
        string Rules(bool? password) => ChromeRules.Check(facts with { Title = Title(hwnd) }, password, Address(), Name(root) ?? "", blocked, incognito: false);   // the frame already spoke: facts.Frame
    }

    /// <summary>The biggest visible Document with a web address (the first of equals: an iframe comes after its page).
    /// False = the call failed. <paramref name="seen"/>[2..4]: the documents, those off screen, those with a web address.
    /// <paramref name="pages"/>: every one on show with a web address (told in the same call).</summary>
    private static bool PickDocument(void* root, out void* doc, int[] seen, List<(string Url, long Area)>? pages = null)
    {
        doc = null;
        seen[2] = seen[3] = seen[4] = seen[5] = 0;
        long biggest = -1;
        void* cond = Condition(PControlType, new Variant { Vt = VT_I4, Int = CDocument }), cache = Cache(PBoundingRectangle, PIsOffscreen, PValue, PLegacyValue), all = null;
        try
        {
            InTime();
            if (((delegate* unmanaged[Stdcall]<void*, int, void*, void*, void**, int>)Slot(root, FindAllBuildCache))(root, ScopeDescendants, cond, cache, &all) < 0) return false;
            long best = -1;
            int* r = stackalloc int[4];   // left, top, right, bottom
            for (int i = 0, n = Length(all); i < n; i++)
            {
                void* e = Item(all, i);
                if (e == null) continue;
                int off = 0;
                ((delegate* unmanaged[Stdcall]<void*, int*, int>)Slot(e, CachedBoundingRectangle))(e, r);
                ((delegate* unmanaged[Stdcall]<void*, int*, int>)Slot(e, CachedIsOffscreen))(e, &off);
                long area = (long)(r[2] - r[0]) * (r[3] - r[1]);
                var address = CachedText(e, PValue) ?? CachedText(e, PLegacyValue);
                bool web = address != null && (address.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || address.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
                seen[2]++;
                if (area > biggest) { biggest = area; seen[5] = Array.IndexOf(AddrKinds, ChromeRules.AddrKind(address)); }
                if (off != 0) seen[3]++;
                if (web) seen[4]++;
                if (off == 0 && web) pages?.Add((address!, area));
                if (off == 0 && web && area > best) { Free(doc); doc = e; best = area; }
                else Free(e);
            }
            return true;
        }
        finally { Free(all); Free(cache); Free(cond); }
    }

    /// <summary>Whether the page holds a password box anywhere (focused or not); null = could not tell.</summary>
    private static bool? HasPassword(void* doc)
    {
        void* cond = Condition(PIsPassword, new Variant { Vt = VT_BOOL, Int = -1 }), e = null;
        try
        {
            InTime();
            if (((delegate* unmanaged[Stdcall]<void*, int, void*, void**, int>)Slot(doc, FindFirst))(doc, ScopeDescendants, cond, &e) < 0) return null;
            return e != null;
        }
        finally { Free(e); Free(cond); }
    }

    /// <summary>
    /// Whether the browser's own controls (not the page) carry a private-window mark. Probe 2: Chrome 158's Incognito window
    /// is titled "page - Google Chrome", with no word of it. Null = it could not tell.
    /// </summary>
    private static bool? Private(void* root, void* doc)
    {
        void* any = null;
        try
        {
            foreach (var w in PrivateWords)
            {
                var v = new Variant { Vt = VT_BSTR, Ptr = Marshal.StringToBSTR(w) };
                void* c = null;
                int hr = ((delegate* unmanaged[Stdcall]<void*, int, Variant, int, void**, int>)Slot(_uia, CreatePropertyConditionEx))(_uia, PName, v, 3, &c);   // ignore case, substring
                VariantClear(&v);
                if (hr < 0 || c == null) return null;
                if (any == null) { any = c; continue; }
                void* both = null;
                hr = ((delegate* unmanaged[Stdcall]<void*, void*, void*, void**, int>)Slot(_uia, CreateOrCondition))(_uia, any, c, &both);
                Free(any);
                Free(c);
                any = both;
                if (hr < 0 || any == null) return null;
            }
            int inWindow = Count(root, any), inPage = Count(doc, any);
            return inWindow < 0 || inPage < 0 ? null : inWindow > inPage;   // a page about Incognito is not an Incognito window
        }
        finally { Free(any); }
    }

    private static int Count(void* e, void* condition)
    {
        void* all = null;
        InTime();
        if (((delegate* unmanaged[Stdcall]<void*, int, void*, void**, int>)Slot(e, FindAll))(e, ScopeDescendants, condition, &all) < 0) return -1;
        try { return Length(all); }
        finally { Free(all); }
    }

    private static string? PatternText(void* doc)
    {
        void* pattern = null, range = null;
        Guid iid = IidTextPattern;
        try
        {
            InTime();
            if (((delegate* unmanaged[Stdcall]<void*, int, Guid*, void**, int>)Slot(doc, GetCurrentPatternAs))(doc, TextPatternId, &iid, &pattern) < 0 || pattern == null) return null;
            InTime();
            if (((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(pattern, DocumentRange))(pattern, &range) < 0 || range == null) return null;
            nint s = 0;
            InTime();
            if (((delegate* unmanaged[Stdcall]<void*, int, nint*, int>)Slot(range, RangeGetText))(range, ChromeText.Max * 2, &s) < 0) return null;
            return Bstr(s);
        }
        finally { Free(range); Free(pattern); }
    }

    /// <summary>
    /// The page's whole tree in one cross-process call (raw view), then its leaves' names in tree order: the words as the
    /// page wrote them (a table cell keeps its words in its own name). An edit box gives nothing, an image not its alt.
    /// Password = any edit box that is one; null when the tree could not be read. <paramref name="shown"/> (24/12, a look at his
    /// screen): only what is on show, nothing from inside an edit box (a web page's writing box holds his words as leaves), a
    /// title bar or a scroll bar, and never <paramref name="title"/>.
    /// </summary>
    private static (string Text, List<(string?, string?)> Links, bool? Password) Walk(void* doc, bool shown = false, string? title = null)
    {
        var links = new List<(string?, string?)>();
        var b = new System.Text.StringBuilder();
        bool password = false;
        void* raw = null, cache = Cache(PControlType, PName, PValue, PLegacyValue, PIsPassword, PIsOffscreen), tree = null;
        try
        {
            ((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(_uia, RawViewCondition))(_uia, &raw);
            ((delegate* unmanaged[Stdcall]<void*, int, int>)Slot(cache, PutTreeScope))(cache, ScopeSubtree);
            ((delegate* unmanaged[Stdcall]<void*, void*, int>)Slot(cache, PutTreeFilter))(cache, raw);   // the default is the control view
            InTime();
            if (((delegate* unmanaged[Stdcall]<void*, void*, void**, int>)Slot(doc, BuildUpdatedCache))(doc, cache, &tree) < 0 || tree == null) return ("", links, null);
            Visit(tree, 0);
            InTime();   // cut in the middle: not the page's words
            return (b.ToString(), links, password);
        }
        finally { Free(tree); Free(cache); Free(raw); }

        void Visit(void* e, int depth)
        {
            if (_clock.Over) return;
            int type = 0;
            ((delegate* unmanaged[Stdcall]<void*, int*, int>)Slot(e, CachedControlType))(e, &type);
            if (type == CHyperlink && links.Count < 500) links.Add((CachedName_(e), CachedText(e, PValue) ?? CachedText(e, PLegacyValue)));
            if (type == CEdit) password |= CachedBool(e, PIsPassword);   // never what he typed
            if (shown && type is CEdit or CTitleBar or CScrollBar) return;
            void* children = null;
            ((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(e, GetCachedChildren))(e, &children);
            int n = Length(children);
            if (n == 0 && type is not (CEdit or CImage) && b.Length < ChromeText.Max * 2 && CachedName_(e) is { Length: > 0 } name
                && !(shown && (name == title || CachedBool(e, PIsOffscreen))))
                b.Append(name).Append('\n');
            for (int i = 0; i < n && depth < 256; i++)
            {
                void* c = Item(children, i);
                if (c == null) continue;
                Visit(c, depth + 1);
                Free(c);
            }
            Free(children);
        }
    }

    /// <summary>InternalGetWindowText: no message to the window, so a hung browser cannot hold it.</summary>
    private static string Title(nint h)
    {
        var b = stackalloc char[1024];
        return new(b, 0, InternalGetWindowText(h, b, 1024));
    }

    // ---- the COM plumbing
    private static void* Slot(void* obj, int index) => (*(void***)obj)[index];

    private static void Free(void* obj)
    {
        if (obj != null) ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(obj, 2))(obj);
    }

    private static void* Condition(int property, Variant v)
    {
        void* c = null;
        int hr = ((delegate* unmanaged[Stdcall]<void*, int, Variant, void**, int>)Slot(_uia, CreatePropertyCondition))(_uia, property, v, &c);
        return hr < 0 || c == null ? throw new COMException("condition", hr) : c;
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
        InTime();
        return ((delegate* unmanaged[Stdcall]<void*, nint*, int>)Slot(e, CurrentName))(e, &s) < 0 ? null : Bstr(s);
    }

    private static string? CachedName_(void* e)
    {
        nint s = 0;
        return ((delegate* unmanaged[Stdcall]<void*, nint*, int>)Slot(e, CachedName))(e, &s) < 0 ? null : Bstr(s);
    }

    private static string? Text(void* e, int property)
    {
        InTime();
        return Text(e, property, GetCurrentPropertyValue);
    }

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
