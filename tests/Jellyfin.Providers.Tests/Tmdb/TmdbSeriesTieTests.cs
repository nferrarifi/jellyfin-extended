using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Providers.Plugins.Tmdb;
using TMDbLib.Objects.Search;
using Xunit;

namespace Jellyfin.Providers.Tests.Tmdb
{
    public static class TmdbSeriesTieTests
    {
        private static readonly TmdbUtils.LocalSeason Season1Of13 = new(13, 13);

        [Fact]
        public static void FindTopMatches_TitleShownInTheUsersLanguage_BeatsTheRemakeKeepingTheOriginalName()
        {
            // The remake is shown as "The Simulators" but keeps "Los simuladores" as its original name, and TMDb lists it first
            IReadOnlyList<SearchTv> results =
            [
                Series(62302, "The Simulators", "Los simuladores", 2008, "MX"),
                Series(332, "Los simuladores", "Los simuladores", 2002, "AR"),
                Series(69921, "Los simuladores", "Los simuladores", 2006, "ES")
            ];

            var top = TmdbUtils.FindTopMatches(results, "Los Simuladores", 0);

            // The original and the Spanish version both match the shown title, so they still tie
            Assert.Equal([332, 69921], top.Select(series => series.Id));
        }

        [Fact]
        public static void FindTopMatches_OneClearWinner_IsNotATie()
        {
            IReadOnlyList<SearchTv> results =
            [
                Series(1, "Doc Martin", "Doc Martin", 2004, "GB"),
                Series(2, "Doc", "Doc", 2001, "US")
            ];

            Assert.Equal([2], TmdbUtils.FindTopMatches(results, "Doc", 0).Select(series => series.Id));
        }

        [Fact]
        public static void FindTopMatches_SameTitle_KeepsTmdbOrder()
        {
            IReadOnlyList<SearchTv> results =
            [
                Series(2316, "The Office", "The Office", 2005, "US"),
                Series(2996, "The Office", "The Office", 2001, "GB"),
                Series(4, "Other Show", "Other Show", 2010, "US")
            ];

            Assert.Equal([2316, 2996], TmdbUtils.FindTopMatches(results, "The Office", 0).Select(series => series.Id));
        }

        [Fact]
        public static void FindTopMatches_YearSeparatesTies()
        {
            IReadOnlyList<SearchTv> results =
            [
                Series(2316, "The Office", "The Office", 2005, "US"),
                Series(2996, "The Office", "The Office", 2001, "GB")
            ];

            Assert.Equal([2996], TmdbUtils.FindTopMatches(results, "The Office", 2001).Select(series => series.Id));
        }

        [Fact]
        public static void FindTopMatches_NothingMatches_ReturnsTmdbsFirstResultOnly()
        {
            IReadOnlyList<SearchTv> results =
            [
                Series(1, "Alpha", "Alpha", 2000, "US"),
                Series(2, "Beta", "Beta", 2000, "US")
            ];

            Assert.Equal([1], TmdbUtils.FindTopMatches(results, "Something Else Entirely", 0).Select(series => series.Id));
            Assert.Empty(TmdbUtils.FindTopMatches(null, "Anything", 0));
        }

        [Fact]
        public static void NarrowSeriesTies_RulesOutSeriesWithoutTheLocalSeasons()
        {
            // The Office: the British series has two seasons and the American one has nine
            var uk = Tie(2996, "GB", (1, 6), (2, 6));
            var us = Tie(2316, "US", (1, 6), (2, 22), (3, 23), (4, 19));
            var local = new Dictionary<int, TmdbUtils.LocalSeason> { [1] = new(6, 6), [3] = new(5, 5) };

            var narrowed = TmdbUtils.NarrowSeriesTies([uk, us], local, "GB");

            Assert.Equal([2316], narrowed.Select(tie => tie.Result.Id));
        }

        [Fact]
        public static void NarrowSeriesTies_RulesOutSeriesWhoseSeasonEndsBeforeTheLocalEpisodes()
        {
            var spain = Tie(69921, "ES", (1, 6), (2, 11));
            var original = Tie(332, "AR", (1, 13), (2, 11));

            var narrowed = TmdbUtils.NarrowSeriesTies([spain, original], new Dictionary<int, TmdbUtils.LocalSeason> { [1] = Season1Of13 }, null);

            Assert.Equal([332], narrowed.Select(tie => tie.Result.Id));
        }

        [Fact]
        public static void NarrowSeriesTies_LocalFilesCannotTellThemApart_KeepsBothAndPrefersTheUsersCountry()
        {
            // Both have thirteen episodes in season one, and the local second season of ten fits in either
            var remake = Tie(62302, "MX", (1, 13), (2, 18));
            var original = Tie(332, "AR", (1, 13), (2, 11));
            var local = new Dictionary<int, TmdbUtils.LocalSeason> { [1] = Season1Of13, [2] = new(10, 10) };

            var narrowed = TmdbUtils.NarrowSeriesTies([remake, original], local, "ar");

            Assert.Equal([332, 62302], narrowed.Select(tie => tie.Result.Id));
        }

        [Fact]
        public static void NarrowSeriesTies_NoCountryMatch_PrefersExactSeasonCountsThenTmdbOrder()
        {
            var first = Tie(1, "US", (1, 22));
            var second = Tie(2, "GB", (1, 6));
            var local = new Dictionary<int, TmdbUtils.LocalSeason> { [1] = new(6, 6) };

            Assert.Equal([2, 1], TmdbUtils.NarrowSeriesTies([first, second], local, "AR").Select(tie => tie.Result.Id));

            // Nothing to compare: TMDb's order is kept
            Assert.Equal([1, 2], TmdbUtils.NarrowSeriesTies([first, second], null, null).Select(tie => tie.Result.Id));
        }

        [Fact]
        public static void NarrowSeriesTies_EverySeriesRuledOut_KeepsAllOfThem()
        {
            var one = Tie(1, "US", (1, 3));
            var two = Tie(2, "GB", (1, 4));
            var local = new Dictionary<int, TmdbUtils.LocalSeason> { [1] = new(10, 10) };

            Assert.Equal([1, 2], TmdbUtils.NarrowSeriesTies([one, two], local, null).Select(tie => tie.Result.Id));
        }

        [Fact]
        public static void NarrowSeriesTies_UnknownSeasons_AreNotRuledOut()
        {
            var unknown = new TmdbUtils.SeriesTie(Series(1, "A", "A", 2000, "US"), null);
            var known = Tie(2, "GB", (1, 3));
            var local = new Dictionary<int, TmdbUtils.LocalSeason> { [1] = new(10, 10) };

            Assert.Equal([1], TmdbUtils.NarrowSeriesTies([unknown, known], local, null).Select(tie => tie.Result.Id));
        }

        [Fact]
        public static void NarrowSeriesTies_SpecialsAreIgnored()
        {
            var tie = Tie(1, "US", (1, 5));
            var local = new Dictionary<int, TmdbUtils.LocalSeason> { [0] = new(3, 3), [1] = new(5, 5) };

            Assert.Single(TmdbUtils.NarrowSeriesTies([tie], local, null));
        }

        private static TmdbUtils.SeriesTie Tie(int id, string country, params (int Season, int Episodes)[] seasons)
            => new(Series(id, "Show", "Show", 2000, country), seasons.ToDictionary(s => s.Season, s => s.Episodes));

        private static SearchTv Series(int id, string name, string originalName, int year, string country)
            => new()
            {
                Id = id,
                Name = name,
                OriginalName = originalName,
                FirstAirDate = new DateTime(year, 6, 1, 0, 0, 0, DateTimeKind.Utc),
                OriginCountry = [country]
            };
    }
}
