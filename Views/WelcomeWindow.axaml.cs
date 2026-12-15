using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using KeyboardLayoutFixer.Services;

namespace KeyboardLayoutFixer.Views
{
    /// <summary>
    /// Shown on first run (and from the tray's "How to use"): where the app lives, how to use it,
    /// and where Settings are. The app has no other visible window, so without this new users
    /// can't tell it's running.
    /// </summary>
    public partial class WelcomeWindow : Window
    {
        private readonly string _hotkey;

        /// <summary>The user clicked "Open Settings".</summary>
        public event EventHandler? OpenSettingsRequested;

        public WelcomeWindow() : this("Alt+Q") { }

        public WelcomeWindow(string hotkey)
        {
            InitializeComponent();
            _hotkey = hotkey;
            HotkeyBadge.Text = hotkey;
            ApplyTexts();
            Loc.LanguageChanged += OnLanguageChanged;
            Closed += (_, _) => Loc.LanguageChanged -= OnLanguageChanged;

            // The taskbar picture follows Windows' own layout: in right-to-left Windows (e.g. Hebrew)
            // the clock and hidden icons are on the left, whatever language this app shows.
            TrayPicture.FlowDirection = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft
                ? FlowDirection.RightToLeft
                : FlowDirection.LeftToRight;

            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Close();
            };
        }

        private void OnLanguageChanged(object? sender, EventArgs e) => ApplyTexts();

        // Word joiners keep "Alt+Q" on one line when the sentence wraps
        private void ApplyTexts() =>
            Step2Text.Text = Loc.Get("Welcome.Step2Text", _hotkey.Replace("+", "\u2060+\u2060"));

        private void OpenSettingsButton_Click(object? sender, RoutedEventArgs e)
        {
            Close();
            OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
        }

        private void GotItButton_Click(object? sender, RoutedEventArgs e) => Close();

        private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        }
    }
}
