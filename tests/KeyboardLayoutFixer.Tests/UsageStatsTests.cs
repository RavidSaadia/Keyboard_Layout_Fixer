using System.Text.Json;
using KeyboardLayoutFixer.Models;
using Xunit;

namespace KeyboardLayoutFixer.Tests
{
    public class UsageStatsTests
    {
        private static readonly DateTime Day = new(2026, 12, 15, 10, 0, 0);

        [Fact]
        public void Record_CountsDirectionByTheOriginalsAlphabet()
        {
            var stats = new UsageStats();
            stats.Record("akuo", "שלום", Day);             // typed in English letters
            stats.Record("ישםפ", "hello", Day);             // typed in Hebrew letters
            stats.Record("akuo עולם", "שלום ugkO", Day);   // mixed, mostly English
            Assert.Equal(2, stats.EnglishToHebrew);
            Assert.Equal(1, stats.HebrewToEnglish);
        }

        [Fact]
        public void Record_CountsOnlyCharactersThatChanged()
        {
            var stats = new UsageStats();
            stats.Record("akuo 123", "שלום 123", Day);
            Assert.Equal(4, stats.CharactersFixed);
            Assert.Equal(Day, stats.Since);

            stats.Record("t", "א", Day.AddDays(3));
            Assert.Equal(5, stats.CharactersFixed);
            Assert.Equal(Day, stats.Since); // first day is kept
        }

        [Fact]
        public void LastSevenDays_IncludesTodayAndSixDaysBack()
        {
            var stats = new UsageStats();
            stats.Record("a", "ש", Day.AddDays(-7)); // 8 days ago counting today: outside
            stats.Record("a", "ש", Day.AddDays(-6));
            stats.Record("a", "ש", Day.AddDays(-1));
            stats.Record("a", "ש", Day);
            stats.Record("a", "ש", Day);
            Assert.Equal(4, stats.LastSevenDays(Day));
        }

        [Fact]
        public void OldDaysArePruned()
        {
            var stats = new UsageStats();
            stats.Record("a", "ש", Day.AddDays(-60));
            stats.Record("a", "ש", Day);
            Assert.Single(stats.Daily);
            Assert.Equal(2, stats.EnglishToHebrew); // totals are kept
        }

        [Fact]
        public void TimeSaved_UsesCharactersFixed()
        {
            var stats = new UsageStats { CharactersFixed = 300 };
            Assert.Equal(TimeSpan.FromSeconds(300 * UsageStats.SecondsSavedPerCharacter), stats.TimeSaved);
        }

        [Fact]
        public void SurvivesASaveAndLoad()
        {
            var settings = new AppSettings { ConversionCount = 3 };
            settings.Stats.Record("akuo", "שלום", Day);

            var loaded = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
            Assert.Equal(1, loaded.Stats.EnglishToHebrew);
            Assert.Equal(4, loaded.Stats.CharactersFixed);
            Assert.Equal(1, loaded.Stats.Daily["2026-12-15"]);
        }

        [Fact]
        public void OldSettingsFileWithoutStats_GetsEmptyStats()
        {
            var loaded = JsonSerializer.Deserialize<AppSettings>("{\"ConversionCount\":40,\"Stats\":null}")!;
            loaded.Validate();
            Assert.NotNull(loaded.Stats);
            Assert.Equal(0, loaded.Stats.EnglishToHebrew);
        }
    }
}
