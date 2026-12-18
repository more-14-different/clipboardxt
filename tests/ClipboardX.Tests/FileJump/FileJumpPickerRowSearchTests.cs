using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpPickerRowSearchTests
{
    [Theory]
    [InlineData("output/chaoyue")]
    [InlineData(@"output\chaoyue")]
    [InlineData("output//chaoyue")]
    [InlineData(@"output\\chaoyue")]
    [InlineData(@"output/\chaoyue")]
    [InlineData(" d://output//chaoyue ")]
    public void MatchesSearch_AcceptsSingleDoubleAndMixedPathSeparators(string query)
    {
        var row = new FileJumpPickerRow("收藏", @"D:\output\chaoyue", true, phrase: "work");

        Assert.True(row.MatchesSearch(query));
        Assert.False(new FileJumpPickerRow("explorer", @"D:\output\other\chaoyue", false).MatchesSearch(query));
    }

    [Theory]
    [InlineData("//server//share//chaoyue")]
    [InlineData(@"\\server\\share\\chaoyue")]
    [InlineData(" //server/share/chaoyue ")]
    public void MatchesSearch_PreservesUncPrefix(string query)
    {
        var row = new FileJumpPickerRow("explorer", @"\\server\share\chaoyue", false);

        Assert.True(row.MatchesSearch(query));
        Assert.False(new FileJumpPickerRow("explorer", @"D:\server\share\chaoyue", false).MatchesSearch(query));
    }

    [Fact]
    public void MatchesSearch_NormalizesCandidatePathSeparators()
    {
        var row = new FileJumpPickerRow("explorer", "D://output//chaoyue//", false);

        Assert.True(row.MatchesSearch(@" d:\output\chaoyue "));
    }

    [Fact]
    public void OrderForDisplay_UsesRecentRankBeforeFavoriteTag()
    {
        var mostRecent = new FileJumpPickerRow("常用", @"D:\Recent", false,
            isRecentFolder: true, recentRank: 0);
        var olderFavorite = new FileJumpPickerRow("常用", @"D:\FavoriteRecent", true,
            isRecentFolder: true, recentRank: 1, favoriteRank: 0);
        var favoriteOnly = new FileJumpPickerRow("收藏", @"D:\FavoriteOnly", true,
            favoriteRank: 1);
        var contextOnly = new FileJumpPickerRow("explorer", @"D:\Context", false,
            contextRank: 0);

        var ordered = FileJumpPickerRowOrdering.OrderForDisplay(
            [contextOnly, olderFavorite, favoriteOnly, mostRecent]).ToList();

        Assert.Equal([mostRecent, olderFavorite, favoriteOnly, contextOnly], ordered);
    }

    [Fact]
    public void OrderForDisplay_PinsPreferredContextPathToTop()
    {
        var mostRecent = new FileJumpPickerRow("常用", @"D:\Recent", false,
            isRecentFolder: true, recentRank: 0);
        var olderFavorite = new FileJumpPickerRow("常用", @"D:\FavoriteRecent", true,
            isRecentFolder: true, recentRank: 1, favoriteRank: 0);
        var contextOnly = new FileJumpPickerRow("explorer", @"D:\Context", false,
            contextRank: 0);

        var ordered = FileJumpPickerRowOrdering.OrderForDisplay(
            [olderFavorite, mostRecent, contextOnly],
            preferredPath: @"D:\Context").ToList();

        Assert.Equal(contextOnly, ordered[0]);
        Assert.Equal(mostRecent, ordered[1]);
        Assert.Equal(olderFavorite, ordered[2]);
    }

    [Fact]
    public void OrderForDisplay_PinsPreferredFavoriteToTop()
    {
        var mostRecent = new FileJumpPickerRow("常用", @"D:\Recent", false,
            isRecentFolder: true, recentRank: 0);
        var favoriteOnly = new FileJumpPickerRow("收藏", @"D:\FavoriteOnly", true,
            favoriteRank: 1);

        var ordered = FileJumpPickerRowOrdering.OrderForDisplay(
            [mostRecent, favoriteOnly],
            preferredPath: @"D:\FavoriteOnly").ToList();

        Assert.Equal(favoriteOnly, ordered[0]);
        Assert.Equal(mostRecent, ordered[1]);
    }

    [Fact]
    public void FavoriteRecentRow_ShowsCommonTagWithoutLosingFavorite()
    {
        var row = new FileJumpPickerRow("收藏", @"D:\Both", true, "work",
            isRecentFolder: true, recentRank: 0, useCount: 6);

        Assert.True(row.IsFavorite);
        Assert.True(row.IsRecentFolder);
        Assert.Contains(row.MetadataChips, chip => chip.Tone == "Recent" && chip.Text == SearchMetadataChip.FormatRecentText(6));
        Assert.Contains(row.MetadataChips, chip => chip.Text == "work");
    }

    [Fact]
    public void ExternalSource_IsRenderedAsSearchableTag()
    {
        var row = new FileJumpPickerRow(
            "常用",
            @"D:\Projects",
            isFavorite: false,
            isRecentFolder: true,
            useCount: 3,
            externalSource: "ahk的win-c");

        Assert.Contains(row.MetadataChips, chip => chip.Tone == "Recent" && chip.Text == SearchMetadataChip.FormatRecentText(3));
        Assert.Contains(row.MetadataChips, chip =>
            chip.Text == "ahk的win-c"
            && chip.Tone == SearchMetadataChip.AutomationTagTone);
        Assert.True(row.MatchesSearch("ahk的win-c"));
    }

    [Fact]
    public void ExternalSources_AreRenderedAsSeparateTags()
    {
        var row = new FileJumpPickerRow(
            "常用",
            @"D:\Projects",
            isFavorite: true,
            isRecentFolder: true,
            useCount: 3,
            externalSource: "cde|yazi|u0-c");

        Assert.Contains(row.MetadataChips, chip => chip.Text == "cde");
        Assert.Contains(row.MetadataChips, chip => chip.Text == "yazi");
        Assert.Contains(row.MetadataChips, chip => chip.Text == "u0-c");
    }

    [Fact]
    public void ClipboardXSources_DropLegacyPrefixAndShareClipboardXTone()
    {
        var row = new FileJumpPickerRow(
            "常用",
            @"D:\Projects",
            isFavorite: true,
            externalSource: "cx-g|l|u0-c");

        Assert.Contains(row.MetadataChips, chip =>
            chip.Text == "g" && chip.Tone == SearchMetadataChip.ClipboardXTagTone);
        Assert.Contains(row.MetadataChips, chip =>
            chip.Text == "l" && chip.Tone == SearchMetadataChip.ClipboardXTagTone);
        Assert.Contains(row.MetadataChips, chip =>
            chip.Text == "u0-c" && chip.Tone == SearchMetadataChip.AutomationTagTone);
        Assert.DoesNotContain(row.MetadataChips, chip => chip.Text.StartsWith("cx-"));
    }

    [Fact]
    public void GuessedFolderName_UsesGeneratedToneWhileCustomPhraseStaysUserTone()
    {
        var row = new FileJumpPickerRow(
            "收藏",
            @"D:\Projects",
            isFavorite: true,
            phrase: "Projects, workspace");

        Assert.Contains(row.MetadataChips, chip =>
            chip.Text == "Projects" && chip.Tone == SearchMetadataChip.GeneratedTagTone);
        Assert.Contains(row.MetadataChips, chip => chip.Text == "workspace" && chip.Tone == "");
    }

    [Fact]
    public void FormatRecentText_AdaptsToLanguage()
    {
        var prev = UiLanguage.Current;
        try
        {
            UiLanguage.Set(UiLanguage.Chinese);
            Assert.Equal("常用 3", SearchMetadataChip.FormatRecentText(3));

            UiLanguage.Set(UiLanguage.English);
            Assert.Equal("Recent 3", SearchMetadataChip.FormatRecentText(3));
        }
        finally
        {
            UiLanguage.Set(prev);
        }
    }

    [Theory]
    [InlineData("常用")]
    [InlineData("收藏")]
    public void MatchesSearch_DoesNotIndexFilterOnlySystemTags(string query)
    {
        var source = query;
        var row = new FileJumpPickerRow(
            source,
            @"D:\Projects",
            isFavorite: source == "收藏",
            isRecentFolder: source == "常用");

        Assert.False(row.MatchesSearch(query));
    }

    [Fact]
    public void MatchesSearch_StillIndexesFavoritePhrase()
    {
        var row = new FileJumpPickerRow(
            "收藏",
            @"D:\Projects",
            isFavorite: true,
            phrase: "workspace");

        Assert.True(row.MatchesSearch("workspace"));
    }

    [Fact]
    public void FavoriteKeywords_AreRenderedAsSeparateMetadataChips()
    {
        var row = new FileJumpPickerRow(
            "收藏",
            @"D:\Projects",
            isFavorite: true,
            phrase: "workspace, client；urgent");

        Assert.Contains(row.MetadataChips, chip => chip.Text == "workspace");
        Assert.Contains(row.MetadataChips, chip => chip.Text == "client");
        Assert.Contains(row.MetadataChips, chip => chip.Text == "urgent");
    }

    [Theory]
    [InlineData("标签")]
    [InlineData("文件夹")]
    public void MatchesSearch_DoesNotIndexInfoFieldLabels(string query)
    {
        var row = new FileJumpPickerRow(
            "收藏",
            @"D:\Projects",
            isFavorite: true,
            phrase: "workspace");

        Assert.False(row.MatchesSearch(query));
    }

    [Theory]
    [InlineData("d tauri ")]
    [InlineData(" d tauri ")]
    public void MatchesSearch_AnchorsAgainstPathBeforeMetadata(string query)
    {
        var row = new FileJumpPickerRow(
            "explorer",
            @"D:\C2D\Desktop\Code\Rust\sTools\komorebi-shortcuts-tauri",
            isFavorite: false,
            phrase: "work");

        Assert.True(row.MatchesSearch(query));
    }

    [Theory]
    [InlineData("d tauri ")]
    [InlineData(" d tauri ")]
    public void MatchesSearch_EndAnchorIgnoresTrailingDirectorySeparator(string query)
    {
        var row = new FileJumpPickerRow(
            "explorer",
            @"D:\C2D\Desktop\Code\Rust\sTools\komorebi-shortcuts-tauri\",
            isFavorite: false);

        Assert.True(row.MatchesSearch(query));
    }
}
