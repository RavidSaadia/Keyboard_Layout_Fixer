using System.Diagnostics;
using KeyboardLayoutFixer.Models;

namespace KeyboardLayoutFixer.Services
{
    /// <summary>
    /// The Google Form behind "Feedback &amp; share", read from its pre-filled link.
    /// The form's questions, in this order: Rating (1-5), Suggestion, and optionally Version and Language.
    /// Without those two, the version and language are added at the end of the suggestion.
    /// </summary>
    public sealed record FeedbackForm(string BaseUrl, string RatingEntry, string SuggestionEntry,
                                      string? VersionEntry = null, string? LanguageEntry = null)
    {
        public string ResponseUrl => BaseUrl + "/formResponse";

        /// <summary>
        /// Parses the link from the form's "Get pre-filled link". Returns null if it isn't one.
        /// The entry.* fields appear in question order.
        /// </summary>
        public static FeedbackForm? Parse(string? prefilledLink)
        {
            if (string.IsNullOrWhiteSpace(prefilledLink) ||
                !Uri.TryCreate(prefilledLink.Trim(), UriKind.Absolute, out var uri) ||
                !uri.Host.EndsWith("docs.google.com", StringComparison.OrdinalIgnoreCase))
                return null;

            int view = uri.AbsolutePath.LastIndexOf('/');
            if (view <= 0) return null;
            string baseUrl = $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath[..view]}";

            var entries = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('=')[0])
                .Where(name => name.StartsWith("entry.", StringComparison.Ordinal))
                .ToList();

            return entries.Count switch
            {
                >= 4 => new FeedbackForm(baseUrl, entries[0], entries[1], entries[2], entries[3]),
                >= 2 => new FeedbackForm(baseUrl, entries[0], entries[1]),
                _ => null,
            };
        }

        /// <summary>The answers as form fields. A rating of 0 (no star chosen) is left out.</summary>
        public Dictionary<string, string> Fields(int rating, string suggestion, string version, string language)
        {
            var fields = new Dictionary<string, string>();
            if (rating is >= 1 and <= 5) fields[RatingEntry] = rating.ToString();

            string text = suggestion.Trim();
            if (VersionEntry != null && LanguageEntry != null)
            {
                fields[VersionEntry] = version;
                fields[LanguageEntry] = language;
            }
            else
            {
                // No Version/Language questions: add them as a last line of the suggestion
                text = (text.Length > 0 ? text + "\n\n" : "") + $"(v{version}, {language})";
            }
            if (text.Length > 0) fields[SuggestionEntry] = text;
            return fields;
        }

        /// <summary>The form in a browser, with the answers already filled in.</summary>
        public string PrefilledUrl(int rating, string suggestion, string version, string language) =>
            BaseUrl + "/viewform?usp=pp_url&" + string.Join("&",
                Fields(rating, suggestion, version, language)
                    .Select(f => $"{f.Key}={Uri.EscapeDataString(f.Value)}"));
    }

    /// <summary>
    /// Feedback (sent only when the user presses Send), sharing, and the one-time "rate it" prompt.
    /// </summary>
    public static class FeedbackService
    {
        /// <summary>
        /// Paste the Google Form's "Get pre-filled link" here. Empty = send through a GitHub issue instead.
        /// </summary>
        public const string PrefilledLink =
            "https://docs.google.com/forms/d/e/1FAIpQLSernsJ_K0pzRFbK8ncNGC_HzhSPWjwQ_4Q4BCF7pTURJPjL1Q/viewform" +
            "?usp=pp_url&entry.1595604403=5&entry.1667430209=test";

        public static readonly FeedbackForm? Form = FeedbackForm.Parse(PrefilledLink);

        /// <summary>What people share: the latest release page.</summary>
        public const string ShareUrl = UpdateService.LatestReleaseUrl;

        /// <summary>First prompt after this many conversions; "Not now" asks again this many later.</summary>
        public const int FirstPromptAt = 25;
        public const int PromptAgainAfter = 100;

        public static string ShareMessage => Loc.Get("Feedback.ShareMessage", ShareUrl);

        public static string WhatsAppUrl => "https://wa.me/?text=" + Uri.EscapeDataString(ShareMessage);

        public static string EmailUrl =>
            "mailto:?subject=" + Uri.EscapeDataString(Loc.Get("Feedback.ShareSubject")) +
            "&body=" + Uri.EscapeDataString(ShareMessage);

        /// <summary>Fallback when no form is set: a new GitHub issue with the answers filled in.</summary>
        public static string GitHubIssueUrl(int rating, string suggestion, string version)
        {
            string stars = rating is >= 1 and <= 5 ? new string('★', rating) + new string('☆', 5 - rating) : "-";
            string body = $"Rating: {stars}\nVersion: {version}\n\n{suggestion.Trim()}";
            return UpdateService.RepoUrl + "/issues/new?title=" + Uri.EscapeDataString("Feedback") +
                   "&body=" + Uri.EscapeDataString(body);
        }

        /// <summary>
        /// Posts the answers to the form. Returns false on any failure (the caller then opens the form instead).
        /// </summary>
        public static async Task<bool> SubmitAsync(FeedbackForm form, int rating, string suggestion,
                                                   string version, string language)
        {
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                using var content = new FormUrlEncodedContent(form.Fields(rating, suggestion, version, language));
                using var response = await client.PostAsync(form.ResponseUrl, content);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        // --- One-time "rate it" prompt (counted only on this computer) ---

        /// <summary>Counts a successful conversion. Returns true when it's time to show the prompt.</summary>
        public static bool CountConversion(AppSettings settings)
        {
            settings.ConversionCount++;
            return settings.RatePromptAt > 0 && settings.ConversionCount >= settings.RatePromptAt;
        }

        /// <summary>"Not now": ask again later.</summary>
        public static void PostponePrompt(AppSettings settings) =>
            settings.RatePromptAt = settings.ConversionCount + PromptAgainAfter;

        /// <summary>"Don't ask again", or the user already gave feedback.</summary>
        public static void StopPrompting(AppSettings settings) => settings.RatePromptAt = 0;

        public static void Open(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }
    }
}
