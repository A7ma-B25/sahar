using Sahar.Core.Mind;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Tests.Mind.Models;

/// <summary>0.34.1 (his «إي», 09/12: «كلشي بدي يكون بالقرص d من نماذج لملفات كبيرة»): her big files move to a folder he
/// picks; her model list follows; his own files stay where they are.</summary>
public sealed class BigFolderTests
{
    private static (string root, string models, string ear, string pointer) Old()
    {
        var root = Path.Combine(Path.GetTempPath(), "sahar-big-" + Guid.NewGuid().ToString("N"));
        var models = Directory.CreateDirectory(Path.Combine(root, "old", "models")).FullName;
        var ear = Directory.CreateDirectory(Path.Combine(root, "old", "ear")).FullName;
        File.WriteAllText(Path.Combine(models, "a.gguf"), "model");
        Directory.CreateDirectory(Path.Combine(models, "sub"));
        File.WriteAllText(Path.Combine(models, "sub", "b.bin"), "b");
        File.WriteAllText(Path.Combine(ear, "x.bin"), "ear");
        var reg = new ModelRegistry(models);
        reg.AddLocal(Path.Combine(models, "a.gguf"), new string('a', 64), 5);
        return (root, models, ear, Path.Combine(root, "big-folder.txt"));
    }

    [Fact]
    public void Move_MovesEverything_RewritesTheList_WritesThePointer()
    {
        var (root, models, ear, pointer) = Old();
        var target = Path.Combine(root, "D", "Sahar");
        Assert.Equal("ok", BigFolder.Move(target, models, ear, pointer));
        Assert.Equal("model", File.ReadAllText(Path.Combine(target, "models", "a.gguf")));
        Assert.Equal("b", File.ReadAllText(Path.Combine(target, "models", "sub", "b.bin")));
        Assert.Equal("ear", File.ReadAllText(Path.Combine(target, "ear", "x.bin")));
        Assert.False(File.Exists(Path.Combine(models, "a.gguf")));
        Assert.Equal(Path.Combine(target, "models", "a.gguf"), new ModelRegistry(Path.Combine(target, "models")).List().Single(m => m.Origin == ModelOrigin.Local).LocalPath);
        Assert.Equal(Path.GetFullPath(target), MindPaths.BigFrom(pointer));
    }

    [Fact]
    public void Move_HisOwnFileElsewhere_StaysWhereItIs()
    {
        var (root, models, ear, pointer) = Old();
        var his = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "his")).FullName, "his.gguf");
        File.WriteAllText(his, "his");
        new ModelRegistry(models).AddLocal(his, new string('b', 64), 3);
        var target = Path.Combine(root, "D");
        Assert.Equal("ok", BigFolder.Move(target, models, ear, pointer));
        Assert.True(File.Exists(his));
        Assert.Contains(new ModelRegistry(Path.Combine(target, "models")).List(), m => m.LocalPath == his);
    }

    [Theory]
    [InlineData(@"relative\folder")]
    [InlineData(@"\\server\share\sahar")]
    public void Move_BadTarget_NothingChanges(string target)
    {
        var (_, models, ear, pointer) = Old();
        Assert.Equal("bad-path", BigFolder.Move(target, models, ear, pointer));
        Assert.True(File.Exists(Path.Combine(models, "a.gguf")));
        Assert.Null(MindPaths.BigFrom(pointer));
    }

    [Fact]
    public void Move_IntoItsOwnFolder_IsRefused()
    {
        var (_, models, ear, pointer) = Old();
        Assert.Equal("bad-path", BigFolder.Move(Path.Combine(models, "inner"), models, ear, pointer));
        Assert.True(File.Exists(Path.Combine(models, "a.gguf")));
    }

    [Fact]
    public void Move_NoSpace_NothingChanges()
    {
        var (root, models, ear, pointer) = Old();
        Assert.Equal("no-space", BigFolder.Move(Path.Combine(root, "D"), models, ear, pointer, free: _ => 1));
        Assert.True(File.Exists(Path.Combine(models, "a.gguf")));
        Assert.Null(MindPaths.BigFrom(pointer));
    }

    [Fact]
    public void Move_AFileInUse_NothingChanges()
    {
        var (root, models, ear, pointer) = Old();
        using (new FileStream(Path.Combine(ear, "x.bin"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal("in-use", BigFolder.Move(Path.Combine(root, "D"), models, ear, pointer));
        Assert.True(File.Exists(Path.Combine(models, "a.gguf")));
    }

    [Fact]
    public void Pointer_MissingOrGone_IsNull()
    {
        var (root, _, _, pointer) = Old();
        Assert.Null(MindPaths.BigFrom(pointer));
        File.WriteAllText(pointer, Path.Combine(root, "nowhere"));
        Assert.Null(MindPaths.BigFrom(pointer));
    }
}
