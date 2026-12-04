#if !GATE_TEST_SEAM
// A release build has no test seam: it has no hostile pages and nothing to run.
Console.WriteLine("release build: no probe inside");
return 2;
#else
using Sahar.Lab;

// Never on a person's PC: it changes the certificate store and runs hostile pages.
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") { Console.WriteLine("this probe runs on GitHub only"); return 2; }
int code = 1;
Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);   // no dialog on a runner
var ui = new Thread(() =>
{
    var form = new Form { Text = "GateProbe", Width = 940, Height = 660, ShowInTaskbar = false };
    form.Shown += async (_, _) =>
    {
        try { code = await new Probe(form.Handle).RunAsync(); }
        catch (Exception e) { Console.WriteLine("FAIL the probe itself: " + e); code = 3; }
        Application.Exit();
    };
    Application.Run(form);
});
ui.SetApartmentState(ApartmentState.STA);
ui.Start();
ui.Join();
return code;
#endif
