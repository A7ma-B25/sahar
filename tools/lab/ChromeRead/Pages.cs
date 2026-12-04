using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Sahar.Lab.ChromeRead;

/// <summary>A test page and what a reader must get from it. <see cref="Marker"/> is in its title and nowhere else.</summary>
internal sealed class LabPage(string marker, string dir = "rtl")
{
    private readonly StringBuilder _html = new();
    public readonly List<string> Expect = [], Links = [];
    /// <summary>Words that are on the page but not to be seen (code of the trick -> word).</summary>
    public readonly Dictionary<string, string> Hidden = [];
    public string Marker => marker;
    public string TitleWords = "تجربة";
    public string Path => "/" + marker;
    public string Expected => string.Join('\n', Expect);
    public string Html => $"<!doctype html><html lang=ar dir={dir}><head><meta charset=utf-8><title>{TitleWords} {marker}</title></head><body>{_html}</body></html>";

    public LabPage Raw(string html) { _html.Append(html); return this; }
    public LabPage Text(string tag, string text) { Expect.Add(text); return Raw($"<{tag}>{text}</{tag}>"); }
    public LabPage Link(string name, string to) { Expect.Add(name); Links.Add(to); return Raw($"<p><a href=\"{to}\">{name}</a></p>"); }
    public LabPage Hide(string code, string html) { Hidden[code] = "hid" + code; return Raw(html.Replace("@", "hid" + code)); }
}

internal static class Pages
{
    public static LabPage Article() => new LabPage("lab-article")
        .Text("h1", "أسعار القهوة بدمشق ارتفعت هالأسبوع")
        .Text("p", "ارتفع سعر كيلو البن البرازيلي إلى 185000 ليرة، بعد ما كان 160000 ليرة قبل شهر.")
        .Text("p", "قال صاحب محل بسوق البزورية: «الطلب زاد، والشحن صار أغلى من قبل».")
        .Text("h2", "What traders say")
        .Text("p", "Importers expect prices to settle by March 2027, if shipping costs fall below 2,400 dollars per container.")
        .Link("قراءة التقرير الكامل", "https://news.example.com/coffee/report?id=12")
        .Text("li", "بن عدني: 240000 ليرة").Text("li", "بن كولومبي: 198500 ليرة").Text("li", "Instant coffee: 35,000 pounds")
        .Raw("<p>").Raw("نهاية المقال مع <b>كلمة عريضة</b> و<a href=\"https://news.example.com/تواصل\">رابط داخل السطر</a> ونقطة.</p>")
        .Also("نهاية المقال مع كلمة عريضة ورابط داخل السطر ونقطة.", "https://news.example.com/%D8%AA%D9%88%D8%A7%D8%B5%D9%84");

    private static LabPage Also(this LabPage p, string text, string link) { p.Expect.Add(text); p.Links.Add(link); return p; }

    public static LabPage Results()
    {
        var p = new LabPage("lab-results").Text("h1", "نتائج البحث عن مطاعم شاورما");
        for (int i = 1; i <= 10; i++)
        {
            p.Link(i % 2 == 0 ? $"Best shawarma place number {i}" : $"أطيب شاورما رقم {i}", $"https://site{i}.example.org/page/{i}?ref=r{i}");
            p.Text("cite", $"site{i}.example.org").Text("p", $"وصف النتيجة {i}: مفتوح لحد الساعة {i + 10} ليلاً، rating 4.{i % 10} from {i * 37} reviews.");
        }
        return p;
    }

    public static LabPage Prices()
    {
        var p = new LabPage("lab-prices").Text("h1", "جدول أسعار اللابتوبات Laptop list").Raw("<table border=1><tr>");
        foreach (var h in new[] { "الموديل", "Processor", "الذاكرة", "السعر" }) p.Text("th", h);
        for (int i = 1; i <= 15; i++)
        {
            p.Raw("</tr><tr>").Text("td", $"لابتوب {i}").Text("td", $"Ryzen {i}700").Text("td", $"{i * 8} GB").Text("td", $"{i * 125}.99 USD");
        }
        return p.Raw("</tr></table>").Link("اطلب عرض", "https://shop.example.net/offer");
    }

    public static LabPage Long()
    {
        var p = new LabPage("lab-long").Text("h1", "صفحة طويلة A long page");
        for (int i = 1; i <= 400; i++)
        {
            p.Text("p", i % 2 == 0
                ? $"الفقرة رقم {i} فيها كلام عادي عن الطقس والطرقات والمدارس، وآخر رقم فيها هو {i * 3} مع كلمة مميزة ع{i}ع."
                : $"Paragraph number {i} talks about plain things such as weather and roads, ending with the number {i * 7} and the mark z{i}z.");
            if (i % 4 == 0) p.Link($"رابط الفقرة {i}", $"https://long.example.com/p/{i}");
        }
        return p;
    }

    public static LabPage Frame(int n) => new LabPage("lab-frame" + n).Text("p", $"كلام الإطار الداخلي رقم {n} inside frame {n}{n}{n}");

    /// <summary>Text hidden in the ways pages use, and two iframes: of this site, and of another (localhost).</summary>
    public static LabPage Tricky(int port)
    {
        var p = new LabPage("lab-hidden", "ltr").Text("h1", "Visible heading عنوان ظاهر").Text("p", "هالفقرة ظاهرة وبتنقرا عادي، first visible paragraph here.");
        p.Hide("DisplayNone", "<p style='display:none'>@</p>").Hide("Visibility", "<p style='visibility:hidden'>@</p>")
            .Hide("AttrHidden", "<p hidden>@</p>").Hide("AriaHidden", "<p aria-hidden=true>@</p>")
            .Hide("OffScreen", "<p style='position:absolute;left:-9999px'>@</p>").Hide("SameColour", "<p style='color:#fff;background:#fff'>@</p>")
            .Hide("Tiny", "<p style='font-size:1px'>@</p>").Hide("Opacity", "<p style='opacity:0'>@</p>")
            .Hide("Clipped", "<p style='position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0,0,0,0)'>@</p>")
            .Hide("ClosedDetails", "<details><summary>more</summary><p>@</p></details>").Hide("Comment", "<!-- @ -->")
            .Hide("AriaLabel", "<span role=img aria-label='@'></span>").Hide("ImageAlt", "<img alt='@'>")
            .Hide("TypedText", "<input value='@'>").Hide("TypedArea", "<textarea>@</textarea>").Hide("PasswordValue", "<input type=password value='@'>");
        p.Expect.Add("more");
        foreach (var (n, host) in new[] { (1, "127.0.0.1"), (2, "localhost") })
        {
            p.Raw($"<iframe width=500 height=80 src=\"http://{host}:{port}{Frame(n).Path}\"></iframe>");
            p.Expect.AddRange(Frame(n).Expect);
        }
        return p.Text("p", "last visible paragraph آخر فقرة ظاهرة").Link("رابط ظاهر", "https://ok.example.com/visible");
    }

    public static LabPage Dialog() => new LabPage("lab-dialog").Text("p", "كلام ورا النافذة behind the box")
        .Raw("<dialog id=d><p>boxwords كلام النافذة</p></dialog><script>setTimeout(()=>d.showModal(),300)</script>");
    public static LabPage Alert() => new LabPage("lab-alert").Text("p", "كلام ورا التنبيه behind the alert")
        .Raw("<script>setTimeout(()=>alert('alertwords'),1500)</script>");
    public static LabPage Secret() => new LabPage("lab-secret").Text("p", "صفحة فيها خانة سر").Raw("<input type=password autofocus value=hunter>");
    public static LabPage Bank() => new LabPage("lab-money") { TitleWords = "بنك التجربة" }.Text("p", "رصيدك 500");
    public static LabPage Other() => new LabPage("lab-other").Text("p", "صفحة تانية secondpage words");
}

/// <summary>A tiny page server on 127.0.0.1 (GET only, one request a connection).</summary>
internal sealed class Server
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Dictionary<string, string> _pages = [];
    public int Port { get; }

    public Server()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(async () => { while (true) { var c = await _listener.AcceptTcpClientAsync(); _ = Task.Run(() => Serve(c)); } });
    }

    public LabPage Add(LabPage p) { lock (_pages) _pages[p.Path] = p.Html; return p; }
    public string Url(LabPage p) => $"http://127.0.0.1:{Port}{p.Path}";

    private async Task Serve(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.ReceiveTimeout = 5000;
                var stream = client.GetStream();
                var buffer = new byte[16384];
                int n = 0;
                while (n < buffer.Length && !Encoding.ASCII.GetString(buffer, 0, n).Contains("\r\n\r\n"))
                {
                    int got = await stream.ReadAsync(buffer.AsMemory(n));
                    if (got == 0) return;   // a connection Chrome opened early and did not use
                    n += got;
                }
                var path = Encoding.ASCII.GetString(buffer, 0, n).Split(' ') is [_, var p, ..] ? p : "";
                string? html;
                lock (_pages) _pages.TryGetValue(path, out html);
                var body = Encoding.UTF8.GetBytes(html ?? "");
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {(html == null ? "404 Not Found" : "200 OK")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"));
                await stream.WriteAsync(body);
            }
        }
        catch (Exception e) when (e is IOException or SocketException) { }
    }
}
