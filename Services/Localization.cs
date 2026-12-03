using System.ComponentModel;
using System.Globalization;
using Avalonia.Media;

namespace KeyboardLayoutFixer.Services
{
    /// <summary>
    /// Current UI language. XAML binds to the indexer (via {l:Tr Key}), so switching updates open windows live.
    /// </summary>
    public class Loc : INotifyPropertyChanged
    {
        public const string English = "en";
        public const string Hebrew = "he";

        public static Loc Current { get; } = new();

        /// <summary>Raised after the language changes, for UI built in code (tray menu).</summary>
        public static event EventHandler? LanguageChanged;

        public event PropertyChangedEventHandler? PropertyChanged;

        private Dictionary<string, string> _strings = Strings.En;

        public string Language { get; private set; } = English;
        public bool IsHebrew => Language == Hebrew;
        public FlowDirection FlowDirection => IsHebrew ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        public string this[string key] =>
            _strings.TryGetValue(key, out var text) ? text
            : Strings.En.TryGetValue(key, out var fallback) ? fallback
            : key;

        public static string Get(string key, params object[] args)
        {
            string text = Current[key];
            return args.Length == 0 ? text : string.Format(text, args);
        }

        public static bool IsSupported(string? language) => language is English or Hebrew;

        /// <summary>Hebrew if Windows' display language is Hebrew, otherwise English.</summary>
        public static string DetectSystemLanguage() =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == Hebrew ? Hebrew : English;

        public void SetLanguage(string language)
        {
            if (!IsSupported(language) || language == Language)
                return;

            Language = language;
            _strings = IsHebrew ? Strings.He : Strings.En;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHebrew)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowDirection)));
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
