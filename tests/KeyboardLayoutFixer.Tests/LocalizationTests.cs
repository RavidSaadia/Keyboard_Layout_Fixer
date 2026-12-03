using System.Text.RegularExpressions;
using Avalonia.Media;
using KeyboardLayoutFixer.Services;
using Xunit;

namespace KeyboardLayoutFixer.Tests
{
    public class LocalizationTests
    {
        [Fact]
        public void EnglishAndHebrew_HaveTheSameKeys()
        {
            Assert.Empty(Strings.En.Keys.Except(Strings.He.Keys));
            Assert.Empty(Strings.He.Keys.Except(Strings.En.Keys));
        }

        [Fact]
        public void NoTranslationIsEmpty()
        {
            Assert.DoesNotContain(Strings.En, kv => string.IsNullOrWhiteSpace(kv.Value));
            Assert.DoesNotContain(Strings.He, kv => string.IsNullOrWhiteSpace(kv.Value));
        }

        [Fact]
        public void Placeholders_MatchBetweenLanguages()
        {
            static string Placeholders(string text) =>
                string.Join(",", Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).OrderBy(v => v));

            foreach (var (key, english) in Strings.En)
                Assert.True(Placeholders(english) == Placeholders(Strings.He[key]), $"Placeholder mismatch in '{key}'");
        }

        [Fact]
        public void SetLanguage_SwitchesTextAndDirection()
        {
            var loc = Loc.Current;
            try
            {
                loc.SetLanguage(Loc.Hebrew);
                Assert.True(loc.IsHebrew);
                Assert.Equal(FlowDirection.RightToLeft, loc.FlowDirection);
                Assert.Equal(Strings.He["Settings.Save"], loc["Settings.Save"]);

                loc.SetLanguage(Loc.English);
                Assert.Equal(FlowDirection.LeftToRight, loc.FlowDirection);
                Assert.Equal("Save", loc["Settings.Save"]);
            }
            finally
            {
                loc.SetLanguage(Loc.English);
            }
        }

        [Fact]
        public void UnknownKey_FallsBackToTheKey_AndUnsupportedLanguageIsIgnored()
        {
            Assert.Equal("No.Such.Key", Loc.Current["No.Such.Key"]);

            Loc.Current.SetLanguage("fr");
            Assert.Equal(Loc.English, Loc.Current.Language);
        }

        [Fact]
        public void Get_FormatsArguments()
        {
            Assert.Equal("You're on the latest version (v1.2.3).", Loc.Get("Check.UpToDate", "1.2.3"));
        }
    }
}
