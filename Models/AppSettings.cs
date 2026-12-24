using System.Text.Json.Serialization;

namespace KeyboardLayoutFixer.Models
{
    /// <summary>
    /// Application settings data class
    /// </summary>
    public class AppSettings
    {
        /// <summary>
        /// Modifier keys for the global hotkey (Ctrl, Alt, Shift, Win)
        /// </summary>
        public HotkeyModifiers HotkeyModifiers { get; set; } = HotkeyModifiers.Alt;

        /// <summary>
        /// The key for the global hotkey
        /// </summary>
        public HotkeyKey HotkeyKey { get; set; } = HotkeyKey.Q;

        /// <summary>
        /// Maximum number of characters to process (0 = unlimited)
        /// </summary>
        public int MaxCharacterLimit { get; set; } = 200;

        /// <summary>
        /// How to handle text that contains both Hebrew and English
        /// </summary>
        public MixedTextMode MixedTextMode { get; set; } = MixedTextMode.ToggleAll;

        /// <summary>
        /// Whether to convert uppercase (CAPS) letters or leave them as-is
        /// </summary>
        public bool ReplaceCaps { get; set; } = false;

        /// <summary>
        /// Whether to automatically switch keyboard language after conversion
        /// </summary>
        public bool SwitchLanguageAfterConvert { get; set; } = true;

        /// <summary>
        /// Whether to start the application automatically when Windows starts
        /// </summary>
        public bool RunAtStartup { get; set; } = true;

        /// <summary>
        /// Whether the hotkey is active (toggled from the tray menu Disable/Enable)
        /// </summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// Whether the Start menu shortcut has a Ctrl+Alt+key shortcut key, which starts the app
        /// even when it isn't running
        /// </summary>
        public bool LaunchHotkeyEnabled { get; set; } = true;

        /// <summary>
        /// The letter or digit of the Ctrl+Alt start shortcut
        /// </summary>
        public string LaunchHotkeyKey { get; set; } = Services.LaunchShortcut.DefaultKey;

        /// <summary>
        /// Whether to check GitHub for a newer version and offer to install it
        /// </summary>
        public bool AutoUpdate { get; set; } = true;

        /// <summary>
        /// UI language ("en" or "he"). Null until chosen; then set from the Windows display language.
        /// </summary>
        public string? Language { get; set; }

        /// <summary>
        /// Successful conversions so far. Kept only on this computer, never sent.
        /// </summary>
        public int ConversionCount { get; set; }

        /// <summary>
        /// Show the "rate it" prompt when ConversionCount reaches this. 0 = never ask again.
        /// </summary>
        public int RatePromptAt { get; set; } = Services.FeedbackService.FirstPromptAt;

        /// <summary>
        /// Usage statistics for the "Your stats" card. Kept only on this computer, never sent.
        /// </summary>
        public UsageStats Stats { get; set; } = new();

        /// <summary>
        /// Validates settings and resets invalid values to defaults
        /// </summary>
        public void Validate()
        {
            if (ConversionCount < 0) ConversionCount = 0;
            if (RatePromptAt < 0) RatePromptAt = 0;
            Stats ??= new UsageStats();
            Stats.Validate(DateTime.Now);

            if (!Services.LaunchShortcut.IsValidKey(LaunchHotkeyKey))
            {
                LaunchHotkeyKey = Services.LaunchShortcut.DefaultKey;
            }

            if (!Services.Loc.IsSupported(Language))
            {
                Language = null;
            }

            if (HotkeyModifiers == HotkeyModifiers.None)
            {
                HotkeyModifiers = HotkeyModifiers.Alt;
            }

            if (HotkeyKey == HotkeyKey.None)
            {
                HotkeyKey = HotkeyKey.Q;
            }

            if (MaxCharacterLimit < 0)
            {
                MaxCharacterLimit = 0;
            }
        }

        /// <summary>
        /// Gets a human-readable description of the hotkey
        /// </summary>
        [JsonIgnore]
        public string HotkeyDescription
        {
            get
            {
                var parts = new List<string>();

                if (HotkeyModifiers.HasFlag(HotkeyModifiers.Control))
                    parts.Add("Ctrl");
                if (HotkeyModifiers.HasFlag(HotkeyModifiers.Alt))
                    parts.Add("Alt");
                if (HotkeyModifiers.HasFlag(HotkeyModifiers.Shift))
                    parts.Add("Shift");
                if (HotkeyModifiers.HasFlag(HotkeyModifiers.Win))
                    parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : "Win");

                parts.Add(HotkeyKey.ToString());

                return string.Join("+", parts);
            }
        }
    }
}
