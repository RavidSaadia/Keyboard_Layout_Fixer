using KeyboardLayoutFixer.Models;
using KeyboardLayoutFixer.Services;
using Xunit;

namespace KeyboardLayoutFixer.Tests
{
    public class FeedbackTests
    {
        private const string Link =
            "https://docs.google.com/forms/d/e/1FAIpQLSabc123/viewform?usp=pp_url" +
            "&entry.111=5&entry.222=test&entry.333=1.0&entry.444=en";

        [Fact]
        public void Parse_ReadsFormAndEntriesInQuestionOrder()
        {
            var form = FeedbackForm.Parse(Link)!;
            Assert.Equal("https://docs.google.com/forms/d/e/1FAIpQLSabc123/formResponse", form.ResponseUrl);
            Assert.Equal(("entry.111", "entry.222", "entry.333", "entry.444"),
                (form.RatingEntry, form.SuggestionEntry, form.VersionEntry, form.LanguageEntry));
        }

        [Theory]
        [InlineData("")]
        [InlineData("not a link")]
        [InlineData("https://example.com/forms/d/e/x/viewform?entry.1=a&entry.2=b&entry.3=c&entry.4=d")]
        [InlineData("https://docs.google.com/forms/d/e/x/viewform?entry.1=a")]
        public void Parse_RejectsAnythingElse(string link) => Assert.Null(FeedbackForm.Parse(link));

        [Fact]
        public void Fields_LeaveOutMissingRatingAndEmptySuggestion()
        {
            var form = FeedbackForm.Parse(Link)!;
            var fields = form.Fields(0, "  ", "1.4.3", "he");
            Assert.Equal(new Dictionary<string, string> { ["entry.333"] = "1.4.3", ["entry.444"] = "he" }, fields);

            fields = form.Fields(4, " more layouts ", "1.4.3", "en");
            Assert.Equal("4", fields["entry.111"]);
            Assert.Equal("more layouts", fields["entry.222"]);
        }

        [Fact]
        public void TwoQuestionForm_PutsVersionAndLanguageInTheSuggestion()
        {
            var form = FeedbackForm.Parse(
                "https://docs.google.com/forms/d/e/abc/viewform?usp=pp_url&entry.10=5&entry.20=test")!;
            Assert.Null(form.VersionEntry);

            var fields = form.Fields(4, " more layouts ", "1.5.0", "he");
            Assert.Equal(new Dictionary<string, string>
            {
                ["entry.10"] = "4",
                ["entry.20"] = "more layouts\n\n(v1.5.0, he)",
            }, fields);

            Assert.Equal("(v1.5.0, en)", form.Fields(5, "", "1.5.0", "en")["entry.20"]);
        }

        [Fact]
        public void TheAppsFormIsSetUp() => Assert.NotNull(FeedbackService.Form);

        [Fact]
        public void PrefilledUrl_EscapesTheText()
        {
            var url = FeedbackForm.Parse(Link)!.PrefilledUrl(5, "שלום & hi", "1.4.3", "he");
            Assert.StartsWith("https://docs.google.com/forms/d/e/1FAIpQLSabc123/viewform?usp=pp_url&", url);
            Assert.Contains("entry.222=" + Uri.EscapeDataString("שלום & hi"), url);
        }

        [Fact]
        public void ShareMessage_ContainsTheLinkInBothLanguages()
        {
            try
            {
                foreach (var lang in new[] { Loc.English, Loc.Hebrew })
                {
                    Loc.Current.SetLanguage(lang);
                    Assert.Contains(FeedbackService.ShareUrl, FeedbackService.ShareMessage);
                    Assert.StartsWith("https://wa.me/?text=", FeedbackService.WhatsAppUrl);
                }
            }
            finally
            {
                Loc.Current.SetLanguage(Loc.English);
            }
        }

        [Fact]
        public void Prompt_ShowsAtThresholdThenFollowsTheAnswer()
        {
            var settings = new AppSettings();
            for (int i = 1; i < FeedbackService.FirstPromptAt; i++)
                Assert.False(FeedbackService.CountConversion(settings));
            Assert.True(FeedbackService.CountConversion(settings));

            // "Not now": quiet for the next 99, asks again on the 100th
            FeedbackService.PostponePrompt(settings);
            for (int i = 1; i < FeedbackService.PromptAgainAfter; i++)
                Assert.False(FeedbackService.CountConversion(settings));
            Assert.True(FeedbackService.CountConversion(settings));

            // "Don't ask again" / sent: never again
            FeedbackService.StopPrompting(settings);
            for (int i = 0; i < 500; i++)
                Assert.False(FeedbackService.CountConversion(settings));
        }
    }
}
