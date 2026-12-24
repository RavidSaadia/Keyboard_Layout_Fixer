using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using KeyboardLayoutFixer.Models;
using KeyboardLayoutFixer.Services;
using System.Text.RegularExpressions;

namespace KeyboardLayoutFixer.Views
{
    public partial class MainWindow : Window
    {
        private SettingsManager _settingsManager;
        private readonly KeyboardLayoutConverter _converter = new();
        private int _appliedNoteStamp; // so an older Apply's timer doesn't hide a newer note
        public event EventHandler? HotkeyChanged;
        public event EventHandler? CheckForUpdatesRequested;
        public event EventHandler? LanguageSwitchRequested;
        public event EventHandler? FeedbackRequested;
        public event EventHandler<bool>? EnabledChangeRequested;
        private bool _refreshingEnabled; // true while RefreshEnabled moves the switch itself

        public MainWindow(SettingsManager settingsManager)
        {
            InitializeComponent();
            _settingsManager = settingsManager;

            VersionText.Text = $"v{App.AppVersion}";
            InitializeKeyComboBox();
            foreach (var c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")
                LaunchKeyComboBox.Items.Add(c.ToString());
            LoadSettings();
            RefreshStats();
            RefreshEnabled();

            // Subscribe to checkbox changes
            CtrlCheckBox.IsCheckedChanged += HotkeyChanged_Event;
            AltCheckBox.IsCheckedChanged += HotkeyChanged_Event;
            ShiftCheckBox.IsCheckedChanged += HotkeyChanged_Event;
            WinCheckBox.IsCheckedChanged += HotkeyChanged_Event;

            // Handle numeric-only input for character limit
            CharLimitTextBox.KeyDown += NumericTextBox_KeyDown;

            // Handle Escape to close
            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    LoadSettings();
                    this.Hide();
                }
            };
        }

        // Preferred size (as in MainWindow.axaml); shrunk on screens too small for it
        private const double PreferredWidth = 520;
        private const double PreferredHeight = 720;

        /// <summary>
        /// Sizes the window to fit the screen's working area (minus the taskbar) before it is shown.
        /// It must run before Show(): resizing an already-open window that can't be resized
        /// leaves its content at the old height, cutting off the footer buttons.
        /// The cards scroll, so a shorter window loses nothing. CenterScreen then centers it.
        /// </summary>
        public void FitToScreen()
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen == null) return;

            var area = screen.WorkingArea;       // physical pixels
            double scale = screen.Scaling;        // e.g. 1.5 at 150% display scaling

            Width = Math.Min(PreferredWidth, area.Width / scale * 0.95);
            Height = Math.Min(PreferredHeight, area.Height / scale * 0.92);
        }

        // Parameterless constructor for XAML designer
        public MainWindow()
        {
            InitializeComponent();
            _settingsManager = new SettingsManager();
        }

        private void InitializeKeyComboBox()
        {
            var keys = new[]
            {
                HotkeyKey.Q, HotkeyKey.W, HotkeyKey.E, HotkeyKey.R, HotkeyKey.T,
                HotkeyKey.Y, HotkeyKey.U, HotkeyKey.I, HotkeyKey.O, HotkeyKey.P,
                HotkeyKey.A, HotkeyKey.S, HotkeyKey.D, HotkeyKey.F, HotkeyKey.G,
                HotkeyKey.H, HotkeyKey.J, HotkeyKey.K, HotkeyKey.L,
                HotkeyKey.Z, HotkeyKey.X, HotkeyKey.C, HotkeyKey.V, HotkeyKey.B,
                HotkeyKey.N, HotkeyKey.M,
                HotkeyKey.F1, HotkeyKey.F2, HotkeyKey.F3, HotkeyKey.F4,
                HotkeyKey.F5, HotkeyKey.F6, HotkeyKey.F7, HotkeyKey.F8,
                HotkeyKey.F9, HotkeyKey.F10, HotkeyKey.F11, HotkeyKey.F12,
                HotkeyKey.Space, HotkeyKey.Enter, HotkeyKey.Tab
            };

            foreach (var key in keys)
            {
                KeyComboBox.Items.Add(key);
            }
        }

        private void LoadSettings()
        {
            var settings = _settingsManager.Settings;

            CtrlCheckBox.IsChecked = settings.HotkeyModifiers.HasFlag(HotkeyModifiers.Control);
            AltCheckBox.IsChecked = settings.HotkeyModifiers.HasFlag(HotkeyModifiers.Alt);
            ShiftCheckBox.IsChecked = settings.HotkeyModifiers.HasFlag(HotkeyModifiers.Shift);
            WinCheckBox.IsChecked = settings.HotkeyModifiers.HasFlag(HotkeyModifiers.Win);

            KeyComboBox.SelectedItem = settings.HotkeyKey;

            CharLimitTextBox.Text = settings.MaxCharacterLimit.ToString();
            ReplaceCapsCheckBox.IsChecked = settings.ReplaceCaps;
            SwitchLanguageCheckBox.IsChecked = settings.SwitchLanguageAfterConvert;
            RunAtStartupCheckBox.IsChecked = settings.RunAtStartup;
            LaunchHotkeyCheckBox.IsChecked = settings.LaunchHotkeyEnabled;
            LaunchKeyComboBox.SelectedItem = settings.LaunchHotkeyKey;
            AutoUpdateCheckBox.IsChecked = settings.AutoUpdate;

            switch (settings.MixedTextMode)
            {
                case MixedTextMode.ToggleAll:
                    ToggleAllRadio.IsChecked = true;
                    break;
                case MixedTextMode.EnglishToHebrewOnly:
                    EnglishToHebrewRadio.IsChecked = true;
                    break;
                case MixedTextMode.HebrewToEnglishOnly:
                    HebrewToEnglishRadio.IsChecked = true;
                    break;
            }

            UpdateHotkeyDisplay();
        }

        private async void SaveButton_Click(object? sender, RoutedEventArgs e)
        {
            if (await SaveFormAsync())
                this.Hide();
        }

        /// <summary>
        /// Saves and keeps the window open; a short note in the footer instead of a dialog.
        /// </summary>
        private async void ApplyButton_Click(object? sender, RoutedEventArgs e)
        {
            if (!await SaveFormAsync())
                return;

            int stamp = ++_appliedNoteStamp;
            AppliedNote.IsVisible = true;
            await Task.Delay(2000);
            if (stamp == _appliedNoteStamp)
                AppliedNote.IsVisible = false;
        }

        /// <summary>
        /// Validates the form and saves it. Shows a dialog and returns false on invalid input or error.
        /// </summary>
        private async Task<bool> SaveFormAsync()
        {
            if (!CtrlCheckBox.IsChecked.GetValueOrDefault() &&
                !AltCheckBox.IsChecked.GetValueOrDefault() &&
                !ShiftCheckBox.IsChecked.GetValueOrDefault() &&
                !WinCheckBox.IsChecked.GetValueOrDefault())
            {
                await Dialogs.ShowAsync(Loc.Get("Dialog.InvalidHotkeyTitle"), Loc.Get("Dialog.NoModifier"),
                    DialogKind.Warning, this);
                return false;
            }

            if (KeyComboBox.SelectedItem == null)
            {
                await Dialogs.ShowAsync(Loc.Get("Dialog.InvalidHotkeyTitle"), Loc.Get("Dialog.NoKey"),
                    DialogKind.Warning, this);
                return false;
            }

            // The fix hotkey and the start key can't both be Ctrl+Alt+same key
            string launchKey = LaunchKeyComboBox.SelectedItem as string ?? LaunchShortcut.DefaultKey;
            if (LaunchHotkeyCheckBox.IsChecked == true &&
                CtrlCheckBox.IsChecked == true && AltCheckBox.IsChecked == true &&
                ShiftCheckBox.IsChecked != true && WinCheckBox.IsChecked != true &&
                KeyComboBox.SelectedItem?.ToString() == launchKey)
            {
                await Dialogs.ShowAsync(Loc.Get("Dialog.InvalidHotkeyTitle"), Loc.Get("Dialog.LaunchKeyClash", "Ctrl+Alt+" + launchKey),
                    DialogKind.Warning, this);
                return false;
            }

            try
            {
                var settings = _settingsManager.Settings;
                bool hotkeyChanged = false;

                HotkeyModifiers newModifiers = HotkeyModifiers.None;
                if (CtrlCheckBox.IsChecked.GetValueOrDefault())
                    newModifiers |= HotkeyModifiers.Control;
                if (AltCheckBox.IsChecked.GetValueOrDefault())
                    newModifiers |= HotkeyModifiers.Alt;
                if (ShiftCheckBox.IsChecked.GetValueOrDefault())
                    newModifiers |= HotkeyModifiers.Shift;
                if (WinCheckBox.IsChecked.GetValueOrDefault())
                    newModifiers |= HotkeyModifiers.Win;

                if (settings.HotkeyModifiers != newModifiers)
                {
                    settings.HotkeyModifiers = newModifiers;
                    hotkeyChanged = true;
                }

                HotkeyKey newKey = (HotkeyKey)KeyComboBox.SelectedItem;
                if (settings.HotkeyKey != newKey)
                {
                    settings.HotkeyKey = newKey;
                    hotkeyChanged = true;
                }

                if (int.TryParse(CharLimitTextBox.Text, out int limit))
                {
                    settings.MaxCharacterLimit = Math.Max(0, limit);
                }

                settings.ReplaceCaps = ReplaceCapsCheckBox.IsChecked.GetValueOrDefault();
                settings.SwitchLanguageAfterConvert = SwitchLanguageCheckBox.IsChecked.GetValueOrDefault();
                settings.RunAtStartup = RunAtStartupCheckBox.IsChecked.GetValueOrDefault();
                StartupManager.Apply(settings.RunAtStartup);
                settings.LaunchHotkeyEnabled = LaunchHotkeyCheckBox.IsChecked.GetValueOrDefault();
                settings.LaunchHotkeyKey = launchKey;
                LaunchShortcut.Apply(settings.LaunchHotkeyEnabled, settings.LaunchHotkeyKey);
                settings.AutoUpdate = AutoUpdateCheckBox.IsChecked.GetValueOrDefault();

                if (ToggleAllRadio.IsChecked.GetValueOrDefault())
                    settings.MixedTextMode = MixedTextMode.ToggleAll;
                else if (EnglishToHebrewRadio.IsChecked.GetValueOrDefault())
                    settings.MixedTextMode = MixedTextMode.EnglishToHebrewOnly;
                else if (HebrewToEnglishRadio.IsChecked.GetValueOrDefault())
                    settings.MixedTextMode = MixedTextMode.HebrewToEnglishOnly;

                _settingsManager.SaveSettings();

                if (hotkeyChanged)
                {
                    HotkeyChanged?.Invoke(this, EventArgs.Empty);
                    RefreshEnabled(); // the "on" text names the hotkey
                }

                return true;
            }
            catch (Exception ex)
            {
                await Dialogs.ShowAsync(Loc.Get("Dialog.ErrorTitle"), Loc.Get("Dialog.SaveError", ex.Message),
                    DialogKind.Error, this);
                return false;
            }
        }

        private void CheckUpdatesButton_Click(object? sender, RoutedEventArgs e)
        {
            CheckForUpdatesRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Converts the "Try It" box using the options currently selected in this window (saved or not).
        /// </summary>
        private void TryConvertButton_Click(object? sender, RoutedEventArgs e)
        {
            var mode = EnglishToHebrewRadio.IsChecked.GetValueOrDefault() ? MixedTextMode.EnglishToHebrewOnly
                : HebrewToEnglishRadio.IsChecked.GetValueOrDefault() ? MixedTextMode.HebrewToEnglishOnly
                : MixedTextMode.ToggleAll;

            TryTextBox.Text = _converter.Convert(TryTextBox.Text ?? "", mode, ReplaceCapsCheckBox.IsChecked.GetValueOrDefault());
            TryTextBox.Focus();
        }

        /// <summary>
        /// Fills the "Your stats" card. Called on open, after each conversion and on a language switch.
        /// </summary>
        public void RefreshStats()
        {
            var settings = _settingsManager.Settings;
            var stats = settings.Stats;
            var culture = new System.Globalization.CultureInfo(Loc.Current.IsHebrew ? "he-IL" : "en-US");
            var now = DateTime.Now;

            StatConversions.Text = settings.ConversionCount.ToString("N0", culture);
            StatWeek.Text = stats.LastSevenDays(now).ToString("N0", culture);
            StatCharacters.Text = stats.CharactersFixed.ToString("N0", culture);
            StatTime.Text = FormatTimeSaved(stats.TimeSaved, culture);

            int en = stats.EnglishToHebrew, he = stats.HebrewToEnglish;
            DirectionPanel.IsVisible = en + he > 0;
            if (en + he > 0)
            {
                DirectionBar.ColumnDefinitions[0].Width = new Avalonia.Controls.GridLength(en, Avalonia.Controls.GridUnitType.Star);
                DirectionBar.ColumnDefinitions[1].Width = new Avalonia.Controls.GridLength(he, Avalonia.Controls.GridUnitType.Star);
                EnToHeBar.CornerRadius = new Avalonia.CornerRadius(4, he > 0 ? 0 : 4, he > 0 ? 0 : 4, 4);
                HeToEnBar.CornerRadius = new Avalonia.CornerRadius(en > 0 ? 0 : 4, 4, 4, en > 0 ? 0 : 4);
                EnToHeText.Text = $"{Loc.Get("Stats.EnToHe")}  {en.ToString("N0", culture)}";
                HeToEnText.Text = $"{he.ToString("N0", culture)}  {Loc.Get("Stats.HeToEn")}";
            }

            StatsNote.Text = stats.Since is DateTime since
                ? Loc.Get("Stats.Since", since.ToString("d MMMM yyyy", culture))
                : Loc.Get("Stats.Empty");
        }

        private static string FormatTimeSaved(TimeSpan saved, System.Globalization.CultureInfo culture)
        {
            if (saved.TotalSeconds < 1) return "0";
            if (saved.TotalMinutes < 1) return Loc.Get("Stats.UnderMinute");
            if (saved.TotalHours < 1) return Loc.Get("Stats.Minutes", ((int)saved.TotalMinutes).ToString(culture));
            return Loc.Get("Stats.Hours", saved.TotalHours.ToString("0.#", culture));
        }

        private void FeedbackButton_Click(object? sender, RoutedEventArgs e)
        {
            FeedbackRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Shows whether the hotkey is on. Called on open, after the tray's Disable/Enable,
        /// on a language switch and when a new hotkey is saved.
        /// </summary>
        public void RefreshEnabled()
        {
            var settings = _settingsManager.Settings;
            bool on = settings.IsEnabled;

            _refreshingEnabled = true;
            EnabledSwitch.IsChecked = on;
            _refreshingEnabled = false;

            EnabledDot.Fill = new Avalonia.Media.SolidColorBrush(
                Avalonia.Media.Color.Parse(on ? "#1F9D55" : "#9AA1AE"));
            EnabledTitle.Text = Loc.Get(on ? "Settings.EnabledOn" : "Settings.EnabledOff");
            // Word joiners keep "Alt+Q" on one line
            EnabledText.Text = on
                ? Loc.Get("Settings.EnabledOnText", settings.HotkeyDescription.Replace("+", "\u2060+\u2060"))
                : Loc.Get("Settings.EnabledOffText");
        }

        private void EnabledSwitch_Changed(object? sender, RoutedEventArgs e)
        {
            if (_refreshingEnabled) return;
            EnabledChangeRequested?.Invoke(this, EnabledSwitch.IsChecked == true);
        }

        private void LanguageButton_Click(object? sender, RoutedEventArgs e)
        {
            LanguageSwitchRequested?.Invoke(this, EventArgs.Empty);
        }

        private void CancelButton_Click(object? sender, RoutedEventArgs e)
        {
            LoadSettings();
            this.Hide();
        }

        private void Window_Closing(object? sender, WindowClosingEventArgs e)
        {
            e.Cancel = true;
            this.Hide();
        }

        private void HotkeyChanged_Event(object? sender, RoutedEventArgs e)
        {
            UpdateHotkeyDisplay();
        }

        private void KeyComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            UpdateHotkeyDisplay();
        }

        private void UpdateHotkeyDisplay()
        {
            if (HotkeyDisplay == null) return;

            var parts = new List<string>();

            if (CtrlCheckBox.IsChecked.GetValueOrDefault())
                parts.Add("Ctrl");
            if (AltCheckBox.IsChecked.GetValueOrDefault())
                parts.Add("Alt");
            if (ShiftCheckBox.IsChecked.GetValueOrDefault())
                parts.Add("Shift");
            if (WinCheckBox.IsChecked.GetValueOrDefault())
                parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : "Win");

            if (KeyComboBox.SelectedItem != null)
                parts.Add(KeyComboBox.SelectedItem.ToString()!);

            HotkeyDisplay.Text = parts.Count > 0 ? string.Join("+", parts) : Loc.Get("Settings.NoHotkey");
        }

        private void NumericTextBox_KeyDown(object? sender, KeyEventArgs e)
        {
            // Allow digits, backspace, delete, and navigation keys
            bool isDigit = e.Key >= Key.D0 && e.Key <= Key.D9;
            bool isNumPad = e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9;
            bool isControl = e.Key == Key.Back || e.Key == Key.Delete ||
                           e.Key == Key.Left || e.Key == Key.Right ||
                           e.Key == Key.Home || e.Key == Key.End ||
                           e.Key == Key.Tab;

            if (!isDigit && !isNumPad && !isControl)
            {
                e.Handled = true;
            }
        }

        private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        }

        private void CloseButton_Click(object? sender, RoutedEventArgs e)
        {
            this.Hide();
        }

    }
}
