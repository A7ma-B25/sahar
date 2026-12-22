using Sahar.Core.Activities;
using Sahar.Core.Heart;
using Sahar.Core.Life;

namespace Sahar.Core.Tests.Life;

/// <summary>1أ (10, 11): a file another program holds for a moment is not an empty one: nothing is saved over it. A damaged one
/// is copied to .bad before she starts again.</summary>
public sealed class HeldFileTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-held-").FullName;
    private string At(string name) => Path.Combine(_dir, name);
    public void Dispose() => Directory.Delete(_dir, recursive: true);
    private static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    [Fact]
    public void Heart_Held_SaysUnread_MissingDoesNot()
    {
        HeartStore.Load(At("heart.json"), Now, out bool unread);
        Assert.False(unread);
        Assert.True(HeartStore.Save(At("heart.json"), HeartStore.Load(At("heart.json"), Now), Now));
        using (Hold(At("heart.json"))) HeartStore.Load(At("heart.json"), Now, out unread);
        Assert.True(unread);
        HeartStore.Load(At("heart.json"), Now, out unread);
        Assert.False(unread);
    }

    [Fact]
    public void Heart_Damaged_IsCopiedAside()
    {
        File.WriteAllText(At("heart.json"), "{ half");
        HeartStore.Load(At("heart.json"), Now, out bool unread);
        Assert.False(unread);
        Assert.Equal("{ half", File.ReadAllText(At("heart.json.bad")));
    }

    [Fact]
    public void Life_Held_SaysUnread()
    {
        LifeStore.Save(At("life.json"), LifeState.Empty);
        bool unread;
        using (Hold(At("life.json"))) LifeStore.Load(At("life.json"), out unread);
        Assert.True(unread);
        LifeStore.Load(At("life.json"), out unread);
        Assert.False(unread);
    }

    [Fact]
    public void ScreenTime_HeldAtFirst_AddsToTheDay()
    {
        var first = new ScreenTime(_dir);
        first.Add("Code", TimeSpan.FromMinutes(50), Now);
        first.Save();
        var st = new ScreenTime(_dir);
        using (Hold(Directory.GetFiles(_dir, "*.json").Single()))
        {
            st.Add("Code", TimeSpan.FromMinutes(5), Now);
            st.Save();
        }
        st.Save();
        Assert.Equal(TimeSpan.FromMinutes(55), new ScreenTime(_dir).Total(Now));
        Assert.Equal(TimeSpan.FromMinutes(55), st.Total(Now));
        st.Save();
        Assert.Equal(TimeSpan.FromMinutes(55), new ScreenTime(_dir).Total(Now));   // joined once
    }

    [Fact]
    public void ScreenTime_Damaged_IsCopiedAside()
    {
        File.WriteAllText(At("2026-12-22.json"), "{ half");
        var st = new ScreenTime(_dir);
        st.Add("Code", TimeSpan.FromMinutes(5), Now);
        st.Save();
        Assert.Equal("{ half", File.ReadAllText(At("2026-12-22.json.bad")));
    }

    [Fact]
    public void Shelf_HeldAtFirst_KeepsWhatWasOnIt()
    {
        new Shelf(At("shelf.json")).Add([@"C:\old.png"], Now);
        Shelf s;
        using (Hold(At("shelf.json")))
        {
            s = new Shelf(At("shelf.json"));
            s.Add([@"C:\new.png"], Now);
        }
        s.Add([@"C:\later.png"], Now);
        Assert.Equal([@"C:\old.png", @"C:\new.png", @"C:\later.png"], new Shelf(At("shelf.json")).Items.Select(i => i.Path));
    }

    [Fact]
    public void Shelf_ClearedWhileHeld_TheOldOnesNeverComeBack()
    {
        new Shelf(At("shelf.json")).Add([@"C:\old.png"], Now);
        Shelf s;
        using (Hold(At("shelf.json"))) { s = new Shelf(At("shelf.json")); s.Clear(); }
        s.Add([@"C:\new.png"], Now);
        Assert.Equal([@"C:\new.png"], new Shelf(At("shelf.json")).Items.Select(i => i.Path));
    }

    [Fact]
    public void Shelf_Damaged_IsCopiedAside()
    {
        File.WriteAllText(At("shelf.json"), "[[[");
        new Shelf(At("shelf.json")).Add([@"C:\new.png"], Now);
        Assert.Equal("[[[", File.ReadAllText(At("shelf.json.bad")));
        new Shelf(At("shelf.json")).Clear();
        Assert.False(File.Exists(At("shelf.json.bad")));   // he emptied it: the copy names his files too
    }
}
