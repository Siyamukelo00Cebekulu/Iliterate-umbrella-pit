using PaddockMaster.Cli;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class SaveFolderOptionTests
{
    [Fact]
    public void WithoutTheOptionTheUsualFolderIsUsed()
    {
        Assert.True(SaveFolderOption.TryParse(new[] { "--ascii" }, out string folder, out _));
        Assert.Equal(SaveSlotStore.DefaultDirectory, folder);
    }

    [Fact]
    public void TheOptionPicksAnotherFolder()
    {
        Assert.True(SaveFolderOption.TryParse(new[] { "--ascii", "--saves", "elsewhere" }, out string folder, out _));
        Assert.Equal(Path.GetFullPath("elsewhere"), folder);
    }

    [Theory]
    [InlineData("--saves")]
    [InlineData("--saves", "--ascii")]
    [InlineData("--saves", " ")]
    public void AMissingFolderIsAnErrorNotThePlayersOwnSaves(params string[] arguments)
    {
        Assert.False(SaveFolderOption.TryParse(arguments, out _, out string? error));
        Assert.Contains("needs a folder", error);
    }
}
