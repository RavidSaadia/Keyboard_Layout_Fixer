using System.Globalization;
using System.Text.Json.Serialization;

namespace KeyboardLayoutFixer.Models
{
    /// <summary>
    /// Usage statistics shown in Settings. Stored only in settings.json on this computer, never sent.
    /// The total number of conversions is AppSettings.ConversionCount.
    /// </summary>
    public class UsageStats
    {
        /// <summary>How many days of daily counts are kept (enough for "this week").</summary>
        public const int DaysKept = 31;

        /// <summary>Rough cost of fixing one character by hand: delete it, switch layout, retype it.</summary>
        public const double SecondsSavedPerCharacter = 0.4;

        /// <summary>Conversions of text that was typed in English letters (fixed to Hebrew).</summary>
        public int EnglishToHebrew { get; set; }

        /// <summary>Conversions of text that was typed in Hebrew letters (fixed to English).</summary>
        public int HebrewToEnglish { get; set; }

        /// <summary>Characters that changed, over all conversions.</summary>
        public long CharactersFixed { get; set; }

        /// <summary>When counting started (the first conversion after these stats were added).</summary>
        public DateTime? Since { get; set; }

        /// <summary>Conversions per day, "yyyy-MM-dd" → count, for the last DaysKept days.</summary>
        public Dictionary<string, int> Daily { get; set; } = new();

        /// <summary>
        /// Records one conversion. The direction is whichever alphabet most of the original text was in.
        /// </summary>
        public void Record(string original, string converted, DateTime now)
        {
            Since ??= now;

            int hebrew = original.Count(c => c >= '֐' && c <= '׿');
            int english = original.Count(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
            if (hebrew > english) HebrewToEnglish++;
            else EnglishToHebrew++;

            CharactersFixed += CharactersChanged(original, converted);

            string today = DayKey(now);
            Daily[today] = Daily.GetValueOrDefault(today) + 1;
            Prune(now);
        }

        /// <summary>Conversions in the last 7 days, today included.</summary>
        public int LastSevenDays(DateTime now) =>
            Enumerable.Range(0, 7).Sum(back => Daily.GetValueOrDefault(DayKey(now.AddDays(-back))));

        [JsonIgnore]
        public TimeSpan TimeSaved => TimeSpan.FromSeconds(CharactersFixed * SecondsSavedPerCharacter);

        /// <summary>Characters that differ position by position (the converter maps one character to one).</summary>
        public static int CharactersChanged(string original, string converted)
        {
            int changed = Math.Abs(original.Length - converted.Length);
            for (int i = 0; i < Math.Min(original.Length, converted.Length); i++)
                if (original[i] != converted[i]) changed++;
            return changed;
        }

        public void Validate(DateTime now)
        {
            if (EnglishToHebrew < 0) EnglishToHebrew = 0;
            if (HebrewToEnglish < 0) HebrewToEnglish = 0;
            if (CharactersFixed < 0) CharactersFixed = 0;
            Daily ??= new();
            Prune(now);
        }

        private void Prune(DateTime now)
        {
            string oldest = DayKey(now.AddDays(-(DaysKept - 1)));
            foreach (var day in Daily.Keys.Where(d => string.CompareOrdinal(d, oldest) < 0).ToList())
                Daily.Remove(day);
        }

        private static string DayKey(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
