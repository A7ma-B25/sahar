using Sahar.Core.Mind.Eyes;

namespace Sahar.Engine.Glances;

/// <summary>
/// 0.24 «ممنوع تصوّر» — «أي شباك فيه حقل كلمة سر»: UI Automation's focused element and its IsPassword, read on a pool
/// (MTA) thread with a time limit, through the COM vtables directly (Native AOT: no COM interop types). Null = it could
/// not tell (no UIA, a hung app, a timeout): her eyes then do not look. Nothing of the element is read but these two
/// facts (IsPassword and its process id); never its name or value.
/// </summary>
internal static unsafe class Uia
{
    // IUIAutomation: GetFocusedElement = 8. IUIAutomationElement: get_CurrentProcessId = 20, get_CurrentIsPassword = 35
    // (UIAutomationClient.h vtable order; QueryInterface/AddRef/Release are 0–2).
    private const int GetFocusedElement = 8, CurrentProcessId = 20, CurrentIsPassword = 35, Release = 2;

    /// <summary>One UI Automation read at a time, shared with <see cref="UiaPage"/>.</summary>
    internal static readonly object Gate = new();
    /// <summary>24/12: a short read already under way (a glance's check) is waited for: it made «شو عالشاشة؟» say «مو متأكدة».</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(500);

    /// <summary>Whether the focused element is a password field (and belongs to <paramref name="pid"/> when given).</summary>
    public static bool? FocusedIsPassword(uint pid, TimeSpan limit)
    {
        var clock = new ReadClock(limit);
        var t = Task.Run(() => Read(pid, clock));
        try { return t.Wait(limit) ? t.Result : null; }
        catch (AggregateException) { return null; }
    }

    private static bool? Read(uint pid, ReadClock clock)
    {
        if (!Monitor.TryEnter(Gate, Wait)) return null;   // one still waiting on a hung app: doubt, not a queue
        try
        {
            void* automation = UiaPage.Automation(clock), element = null;
            if (automation == null) return null;
            var vt = *(void***)automation;
            UiaPage.InTime();
            int hr = ((delegate* unmanaged[Stdcall]<void*, void**, int>)vt[GetFocusedElement])(automation, &element);
            if (hr < 0 || element == null) return null;
            try
            {
                var ev = *(void***)element;
                int ownerPid = 0, isPassword = 0;
                UiaPage.InTime();
                if (((delegate* unmanaged[Stdcall]<void*, int*, int>)ev[CurrentProcessId])(element, &ownerPid) < 0) return null;
                UiaPage.InTime();
                if (((delegate* unmanaged[Stdcall]<void*, int*, int>)ev[CurrentIsPassword])(element, &isPassword) < 0) return null;
                if (pid != 0 && ownerPid != (int)pid) return false;   // the focus is elsewhere: not this window's field
                return isPassword != 0;
            }
            finally { ((delegate* unmanaged[Stdcall]<void*, uint>)(*(void***)element)[Release])(element); }
        }
        finally { Monitor.Exit(Gate); }
    }
}
