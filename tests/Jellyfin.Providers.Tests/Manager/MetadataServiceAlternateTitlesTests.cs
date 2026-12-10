using System;
using System.Collections.Generic;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Providers.Manager;
using Xunit;

namespace Jellyfin.Providers.Tests.Manager;

public class MetadataServiceAlternateTitlesTests
{
    private static readonly AlternateTitle[] _oldTitles = [new AlternateTitle { Title = "Old Title" }];
    private static readonly AlternateTitle[] _newTitles = [new AlternateTitle { Title = "Sousou no Frieren", CountryCode = "JP", Type = "Romaji" }];

    [Fact]
    public void MergeBaseItemData_TargetWithoutTitles_TakesSourceTitles()
    {
        var target = Merge(_newTitles, null, replaceData: false);

        Assert.Same(_newTitles, target);
    }

    [Fact]
    public void MergeBaseItemData_TargetWithTitles_KeepsThemUnlessReplacing()
    {
        Assert.Same(_oldTitles, Merge(_newTitles, _oldTitles, replaceData: false));
        Assert.Same(_newTitles, Merge(_newTitles, _oldTitles, replaceData: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MergeBaseItemData_SourceWithoutTitles_NeverClearsTarget(bool replaceData)
    {
        Assert.Same(_oldTitles, Merge(null, _oldTitles, replaceData));
        Assert.Same(_oldTitles, Merge([], _oldTitles, replaceData));
    }

    private static IReadOnlyList<AlternateTitle>? Merge(
        IReadOnlyList<AlternateTitle>? sourceTitles,
        IReadOnlyList<AlternateTitle>? targetTitles,
        bool replaceData)
    {
        var source = new MetadataResult<Series> { Item = new Series { Name = "Frieren", AlternateTitles = sourceTitles! } };
        var target = new MetadataResult<Series> { Item = new Series { Name = "Frieren", AlternateTitles = targetTitles! } };

        MetadataService<Series, SeriesInfo>.MergeBaseItemData(source, target, Array.Empty<MetadataField>(), replaceData, false);

        return target.Item.AlternateTitles;
    }
}
