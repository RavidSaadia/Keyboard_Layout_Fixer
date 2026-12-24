using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using KeyboardLayoutFixer.Models;
using KeyboardLayoutFixer.Platform;
using KeyboardLayoutFixer.Services;
using KeyboardLayoutFixer.Views;
using System.IO;

namespace KeyboardLayoutFixer
{
    public partial class App : Application
    {
        /// <summary>
        /// App version (Major.Minor.Build), taken from &lt;Version&gt; in the csproj / the CI tag.
        /// </summary>
        public static readonly string AppVersion = GetAppVersion();

        private static readonly TimeSpan FirstUpdateCheckDelay = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(24);

        private static Mutex? _mutex;
        private IPlatformServices? _platformServices;
        private SettingsManager _settingsManager = new();
        private KeyboardLayoutConverter _converter = new();
        private MainWindow? _settingsWindow;
        private DispatcherTimer? _updateTimer;
        private bool _updateInProgress;

        // Tray menu items (built in code so their text follows the UI language)
        private FeedbackWindow? _feedbackWindow;
        private WelcomeWindow? _welcomeWindow;
        private NativeMenuItem? _settingsItem, _checkUpdatesItem, _helpItem, _feedbackItem, _languageItem, _toggleItem, _restartItem, _exitItem;

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                try
                {
                    LogDebug("Application starting...");

                    // Crashes otherwise leave no trace (WinExe has no console)
                    Dispatcher.UIThread.UnhandledException += (_, e) => LogDebug($"UNHANDLED UI ERROR: {e.Exception}");
                    AppDomain.CurrentDomain.UnhandledException += (_, e) => LogDebug($"UNHANDLED ERROR: {e.ExceptionObject}");

                    // Single instance check
                    CloseExistingInstances();
                    _mutex = new Mutex(true, "KeyboardLayoutFixer_SingleInstance");

                    // Remove files left by a previous self-update (old instance is closed by now)
                    UpdateService.CleanupLeftovers();

                    // Load settings
                    _settingsManager.LoadSettings();
                    LogDebug("Settings loaded");

                    // UI language: chosen once from the Windows display language, then remembered
                    if (_settingsManager.Settings.Language == null)
                    {
                        _settingsManager.Settings.Language = Loc.DetectSystemLanguage();
                        _settingsManager.SaveSettings();
                    }
                    Loc.Current.SetLanguage(_settingsManager.Settings.Language);

                    // Keep the Windows startup entry in sync with the saved setting
                    // (also re-points it at the current exe if the file was moved)
                    StartupManager.Apply(_settingsManager.Settings.RunAtStartup);

                    // Same for the Start menu shortcut and its Ctrl+Alt start key. Not when rendering
                    // screenshots, which run from bin\ and would point the shortcut there.
                    var args = desktop.Args ?? Array.Empty<string>();
                    if (!args.Contains("--screenshots"))
                    {
                        var error = LaunchShortcut.Apply(_settingsManager.Settings.LaunchHotkeyEnabled,
                                                         _settingsManager.Settings.LaunchHotkeyKey);
                        LogDebug(error == null ? $"Start menu shortcut OK: {LaunchShortcut.ShortcutPath}" : $"Start menu shortcut failed: {error}");
                    }

                    // Create platform services
                    _platformServices = PlatformServiceFactory.Create();
                    LogDebug("Platform services created");

                    // Register global hotkey
                    RegisterHotkey();
                    LogDebug("Hotkey registration attempted");

                    // Tray tooltip with version, and the (localized) tray menu
                    var trayIcons = TrayIcon.GetIcons(this);
                    if (trayIcons?.Count > 0)
                    {
                        trayIcons[0].ToolTipText = $"Keyboard Layout Fixer v{AppVersion}";
                        trayIcons[0].Menu = BuildTrayMenu();
                        // Rebuild rather than rename items, so the native tray menu can't show stale text
                        Loc.LanguageChanged += (_, _) => trayIcons[0].Menu = BuildTrayMenu();
                    }

                    // Periodic update check
                    StartUpdateTimer();

                    // Tray-only app: no main window, shutdown only on explicit request
                    desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                    // First run: explain where the app lives and how to use it
                    if (_settingsManager.IsFirstRun)
                        Dispatcher.UIThread.Post(ShowWelcome);
                    // Started from the Start menu shortcut or its Ctrl+Alt key: show that it's running
                    else if (args.Contains(LaunchShortcut.OpenSettingsArg))
                    {
                        LogDebug("Started from the shortcut, opening Settings");
                        Dispatcher.UIThread.Post(ShowSettings);
                    }

                    // Maintainers: "--screenshots <folder>" saves the README pictures and exits
                    int shots = Array.IndexOf(desktop.Args ?? Array.Empty<string>(), "--screenshots");
                    if (shots >= 0 && desktop.Args!.Length > shots + 1)
                        Dispatcher.UIThread.Post(async () => await SaveScreenshotsAsync(desktop.Args[shots + 1]));

                    desktop.ShutdownRequested += (_, _) =>
                    {
                        _updateTimer?.Stop();
                        _platformServices?.UnregisterHotkey();
                        _platformServices?.Dispose();
                        _mutex?.ReleaseMutex();
                        _mutex?.Dispose();
                    };
                }
                catch (Exception ex)
                {
                    LogDebug($"FATAL ERROR in startup: {ex}");
                    System.Diagnostics.Debug.WriteLine($"FATAL: {ex}");
                    desktop.Shutdown(1);
                }
            }

            base.OnFrameworkInitializationCompleted();
        }

        private static string GetAppVersion()
        {
            var v = typeof(App).Assembly.GetName().Version;
            return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
        }

        // --- Auto-update ---

        private void StartUpdateTimer()
        {
            if (!UpdateService.CanSelfUpdate)
            {
                LogDebug("Auto-update unavailable (not a published single-file exe)");
                return;
            }

            _updateTimer = new DispatcherTimer { Interval = FirstUpdateCheckDelay };
            _updateTimer.Tick += async (_, _) =>
            {
                _updateTimer.Interval = UpdateCheckInterval;
                await CheckForUpdatesAsync();
            };
            _updateTimer.Start();
        }

        /// <param name="manual">
        /// True when the user asked (tray menu / Settings): ignores the AutoUpdate setting and
        /// always reports the result. Timer checks stay silent unless an update is found.
        /// </param>
        private async Task CheckForUpdatesAsync(bool manual = false)
        {
            // The setting is read on every tick, so toggling it in Settings applies without a restart
            if (_updateInProgress || (!manual && !_settingsManager.Settings.AutoUpdate))
                return;

            if (manual && !UpdateService.CanSelfUpdate)
            {
                await Dialogs.ShowAsync(Loc.Get("Check.Title"), Loc.Get("Check.CantSelfUpdate", AppVersion),
                    DialogKind.Info, actionLabel: Loc.Get("Check.OpenDownload"),
                    actionUrl: UpdateService.LatestReleaseUrl);
                return;
            }

            _updateInProgress = true;
            try
            {
                var updater = new UpdateService(AppVersion, LogDebug);
                var latest = await updater.GetLatestReleaseAsync();
                if (latest == null)
                {
                    LogDebug("Update check: no release info");
                    if (manual)
                        await ShowUpdateMessageAsync(Loc.Get("Check.Failed"), DialogKind.Warning);
                    return;
                }
                if (!UpdateService.IsNewer(latest.Version, Version.Parse(AppVersion)))
                {
                    LogDebug($"Update check: up to date (current {AppVersion}, latest {latest.Tag})");
                    if (manual)
                        await ShowUpdateMessageAsync(Loc.Get("Check.UpToDate", AppVersion), DialogKind.Success);
                    return;
                }

                LogDebug($"Update available: {latest.Tag}");
                // The window handles Update now / Later, progress and errors itself
                var window = new UpdateWindow(latest, AppVersion, updater);
                bool installed = await window.ShowAndWaitAsync();

                if (installed)
                    ExitApplication();
                else
                    LogDebug("Update window closed without installing");
            }
            catch (Exception ex)
            {
                LogDebug($"Update check error: {ex}");
            }
            finally
            {
                _updateInProgress = false;
            }
        }

        private static Task ShowUpdateMessageAsync(string message, DialogKind kind) =>
            Dialogs.ShowAsync(Loc.Get("Check.Title"), message, kind);

        private void RegisterHotkey()
        {
            try
            {
                var settings = _settingsManager.Settings;
                _platformServices!.RegisterHotkey(
                    settings.HotkeyModifiers,
                    settings.HotkeyKey,
                    () => Dispatcher.UIThread.Post(OnHotkeyPressed)
                );
                LogDebug($"Hotkey registered: {settings.HotkeyDescription}");
            }
            catch (Exception ex)
            {
                LogDebug($"Hotkey registration failed: {ex}");
                System.Diagnostics.Debug.WriteLine($"Hotkey registration failed: {ex.Message}");
            }
        }

        private void UnregisterHotkey()
        {
            _platformServices?.UnregisterHotkey();
        }

        private async void OnHotkeyPressed()
        {
            if (!_settingsManager.Settings.IsEnabled)
            {
                LogDebug("Hotkey pressed but app is disabled, ignoring");
                return;
            }

            LogDebug("===== HOTKEY PRESSED =====");

            try
            {
                // Wait for modifier keys to release
                await Task.Run(() => _platformServices!.WaitForModifierKeysRelease());
                LogDebug("Modifier keys released");

                // Store original clipboard content
                string? originalClipboard = null;
                try
                {
                    originalClipboard = _platformServices!.GetClipboardText();
                    LogDebug($"Original clipboard: {originalClipboard}");
                }
                catch (Exception ex)
                {
                    LogDebug($"Error reading clipboard: {ex.Message}");
                }

                // Clear clipboard before copy
                _platformServices!.ClearClipboard();
                await Task.Delay(50);

                // Simulate Ctrl+C / Cmd+C
                await _platformServices.SimulateCopyAsync();

                // Read captured text
                string? capturedText = _platformServices.GetClipboardText();
                bool hasSelection = !string.IsNullOrEmpty(capturedText);
                LogDebug($"After Ctrl+C, captured: '{capturedText}', hasSelection: {hasSelection}");

                // If no selection, select all and copy
                if (!hasSelection)
                {
                    await _platformServices.SimulateSelectAllAsync();
                    await _platformServices.SimulateCopyAsync();
                    capturedText = _platformServices.GetClipboardText();
                    LogDebug($"After Select All + Ctrl+C, captured: '{capturedText}'");
                }

                if (string.IsNullOrEmpty(capturedText))
                {
                    LogDebug("No text captured, restoring clipboard");
                    RestoreClipboard(originalClipboard);
                    return;
                }

                // Check character limit
                var settings = _settingsManager.Settings;
                if (settings.MaxCharacterLimit > 0 && capturedText.Length > settings.MaxCharacterLimit)
                {
                    LogDebug($"Text exceeds limit ({capturedText.Length} > {settings.MaxCharacterLimit})");
                    RestoreClipboard(originalClipboard);
                    return;
                }

                // Convert text
                LogDebug($"Captured text: '{capturedText}'");
                string convertedText = _converter.Convert(capturedText, settings.MixedTextMode, settings.ReplaceCaps);
                LogDebug($"Converted text: '{convertedText}'");

                if (convertedText == capturedText)
                {
                    LogDebug("Text unchanged, aborting");
                    RestoreClipboard(originalClipboard);
                    return;
                }

                // Put converted text in clipboard and paste
                _platformServices.SetClipboardText(convertedText);
                await Task.Delay(50);

                await _platformServices.SimulatePasteAsync();
                LogDebug("Paste simulated");

                // Switch keyboard language if enabled
                if (settings.SwitchLanguageAfterConvert)
                {
                    await Task.Delay(50);
                    await _platformServices.SimulateLanguageSwitchAsync();
                    LogDebug("Language switch simulated");
                }

                // Restore original clipboard
                await Task.Delay(200);
                RestoreClipboard(originalClipboard);
                LogDebug("Clipboard restored, done");

                // Usage stats for Settings (kept on this computer only)
                settings.Stats.Record(capturedText, convertedText, DateTime.Now);
                Dispatcher.UIThread.Post(() => _settingsWindow?.RefreshStats());

                // Count it (on this computer only) for the one-time "rate it" prompt
                if (FeedbackService.CountConversion(settings))
                {
                    LogDebug($"Rate prompt after {settings.ConversionCount} conversions");
                    FeedbackService.PostponePrompt(settings); // until the user answers
                    Dispatcher.UIThread.Post(async () =>
                    {
                        await Task.Delay(1500);
                        ShowFeedback(promptMode: true);
                    });
                }
                _settingsManager.SaveSettings();
            }
            catch (Exception ex)
            {
                LogDebug($"Hotkey processing error: {ex}");
            }
        }

        private void RestoreClipboard(string? originalContent)
        {
            try
            {
                if (!string.IsNullOrEmpty(originalContent))
                    _platformServices!.SetClipboardText(originalContent);
                else
                    _platformServices!.ClearClipboard();
            }
            catch { }
        }

        // --- Tray Icon Event Handlers ---

        private void TrayIcon_Clicked(object? sender, EventArgs e)
        {
            ShowSettings();
        }

        private void Settings_Click(object? sender, EventArgs e)
        {
            ShowSettings();
        }

        private async void CheckUpdates_Click(object? sender, EventArgs e)
        {
            await CheckForUpdatesAsync(manual: true);
        }

        /// <summary>The "where is it / how to use it" window (first run and tray "How to use").</summary>
        private void ShowWelcome()
        {
            if (_welcomeWindow != null)
            {
                _welcomeWindow.Activate();
                return;
            }

            _welcomeWindow = new WelcomeWindow(_settingsManager.Settings.HotkeyDescription);
            _welcomeWindow.OpenSettingsRequested += (_, _) => ShowSettings();
            _welcomeWindow.Closed += (_, _) => _welcomeWindow = null;
            _welcomeWindow.Show();
            _welcomeWindow.Activate();
        }

        /// <summary>
        /// Saves the README pictures (welcome in English and Hebrew, Settings, Feedback) as PNGs
        /// with transparent corners, then exits. Nothing is saved to the settings file.
        /// </summary>
        private async Task SaveScreenshotsAsync(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string hotkey = _settingsManager.Settings.HotkeyDescription;
                foreach (var (lang, suffix) in new[] { (Loc.English, ""), (Loc.Hebrew, "-he") })
                {
                    Loc.Current.SetLanguage(lang);
                    await SaveScreenshotAsync(new WelcomeWindow(hotkey), Path.Combine(folder, $"welcome{suffix}.png"));
                    await SaveScreenshotAsync(new MainWindow(_settingsManager), Path.Combine(folder, $"settings{suffix}.png"));
                    await SaveScreenshotAsync(new MainWindow(_settingsManager), Path.Combine(folder, $"settings-startup{suffix}.png"),
                        w => ((MainWindow)w).AutoUpdateCheckBox.BringIntoView());
                    await SaveScreenshotAsync(new FeedbackWindow(), Path.Combine(folder, $"feedback{suffix}.png"));
                }
            }
            catch (Exception ex)
            {
                LogDebug($"Screenshots failed: {ex}");
            }
            ExitApplication();
        }

        private static async Task SaveScreenshotAsync(Window window, string path, Action<Window>? prepare = null)
        {
            window.ShowActivated = false;
            window.Show();
            await Task.Delay(500);
            prepare?.Invoke(window);
            await Task.Delay(300);
            double scale = window.RenderScaling;
            var size = new PixelSize((int)Math.Ceiling(window.Bounds.Width * scale),
                                     (int)Math.Ceiling(window.Bounds.Height * scale));
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale)))
            {
                bitmap.Render(window);
                bitmap.Save(path);
            }
            window.Hide();
        }

        private void Feedback_Click(object? sender, EventArgs e)
        {
            ShowFeedback(promptMode: false);
        }

        /// <summary>
        /// Opens "Feedback &amp; share" (one at a time). Once the user sends feedback or picks
        /// "Don't ask again", the automatic prompt stops for good.
        /// </summary>
        private void ShowFeedback(bool promptMode)
        {
            if (_feedbackWindow != null)
            {
                if (!promptMode) _feedbackWindow.Activate();
                return;
            }

            _feedbackWindow = new FeedbackWindow(promptMode);
            _feedbackWindow.Closed += (_, _) =>
            {
                var settings = _settingsManager.Settings;
                if (_feedbackWindow.WasSent || _feedbackWindow.NeverAsk)
                {
                    FeedbackService.StopPrompting(settings);
                    _settingsManager.SaveSettings();
                }
                _feedbackWindow = null;
            };
            _feedbackWindow.Show();
        }

        private void Toggle_Click(object? sender, EventArgs e)
        {
            SetEnabled(!_settingsManager.Settings.IsEnabled);
        }

        /// <summary>
        /// Turns the hotkey on or off and saves it. Used by the tray's Disable/Enable and the
        /// switch in Settings; both are kept in step.
        /// </summary>
        private void SetEnabled(bool enabled)
        {
            var settings = _settingsManager.Settings;
            if (settings.IsEnabled != enabled)
            {
                settings.IsEnabled = enabled;
                _settingsManager.SaveSettings();
                LogDebug($"App {(enabled ? "enabled" : "disabled")}");
            }
            ApplyTrayTexts();
            _settingsWindow?.RefreshEnabled();
        }

        private void Language_Click(object? sender, EventArgs e)
        {
            SwitchLanguage();
        }

        /// <summary>
        /// Toggles English/Hebrew and saves just the language. Open windows and the tray update live.
        /// </summary>
        private void SwitchLanguage()
        {
            string language = Loc.Current.IsHebrew ? Loc.English : Loc.Hebrew;
            _settingsManager.Settings.Language = language;
            _settingsManager.SaveSettings();
            Loc.Current.SetLanguage(language);
            _settingsWindow?.RefreshStats();
            _settingsWindow?.RefreshEnabled();
            LogDebug($"UI language: {language}");
        }

        private NativeMenu BuildTrayMenu()
        {
            _settingsItem = new NativeMenuItem();
            _settingsItem.Click += Settings_Click;
            _checkUpdatesItem = new NativeMenuItem();
            _checkUpdatesItem.Click += CheckUpdates_Click;
            _helpItem = new NativeMenuItem();
            _helpItem.Click += (_, _) => ShowWelcome();
            _feedbackItem = new NativeMenuItem();
            _feedbackItem.Click += Feedback_Click;
            _languageItem = new NativeMenuItem();
            _languageItem.Click += Language_Click;
            _toggleItem = new NativeMenuItem();
            _toggleItem.Click += Toggle_Click;
            _restartItem = new NativeMenuItem();
            _restartItem.Click += Restart_Click;
            _exitItem = new NativeMenuItem();
            _exitItem.Click += Exit_Click;

            var menu = new NativeMenu();
            menu.Items.Add(_settingsItem);
            menu.Items.Add(_checkUpdatesItem);
            menu.Items.Add(_helpItem);
            menu.Items.Add(_feedbackItem);
            menu.Items.Add(_languageItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(_toggleItem);
            menu.Items.Add(_restartItem);
            menu.Items.Add(_exitItem);

            ApplyTrayTexts();
            return menu;
        }

        private void ApplyTrayTexts()
        {
            if (_settingsItem == null) return;

            _settingsItem.Header = Loc.Get("Tray.Settings");
            _checkUpdatesItem!.Header = Loc.Get("Tray.CheckUpdates");
            _helpItem!.Header = Loc.Get("Tray.Help");
            _feedbackItem!.Header = Loc.Get("Tray.Feedback");
            _languageItem!.Header = Loc.Get("Lang.SwitchTo");
            _toggleItem!.Header = Loc.Get(_settingsManager.Settings.IsEnabled ? "Tray.Disable" : "Tray.Enable");
            _restartItem!.Header = Loc.Get("Tray.Restart");
            _exitItem!.Header = Loc.Get("Tray.Exit");
        }

        private void Restart_Click(object? sender, EventArgs e)
        {
            RestartApplication();
        }

        private void Exit_Click(object? sender, EventArgs e)
        {
            ExitApplication();
        }

        private void ShowSettings()
        {
            if (_settingsWindow == null || !_settingsWindow.IsVisible)
            {
                _settingsWindow = new MainWindow(_settingsManager);
                _settingsWindow.HotkeyChanged += OnHotkeyChanged;
                _settingsWindow.CheckForUpdatesRequested += async (_, _) => await CheckForUpdatesAsync(manual: true);
                _settingsWindow.LanguageSwitchRequested += (_, _) => SwitchLanguage();
                _settingsWindow.FeedbackRequested += (_, _) => ShowFeedback(promptMode: false);
                _settingsWindow.EnabledChangeRequested += (_, enabled) => SetEnabled(enabled);
                _settingsWindow.FitToScreen();
                _settingsWindow.Show();
            }
            else
            {
                _settingsWindow.Activate();
            }
        }

        private void OnHotkeyChanged(object? sender, EventArgs e)
        {
            UnregisterHotkey();
            RegisterHotkey();
        }

        private void RestartApplication()
        {
            var exePath = Environment.ProcessPath;
            if (exePath != null)
            {
                System.Diagnostics.Process.Start(exePath);
            }
            ExitApplication();
        }

        private void ExitApplication()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
            }
        }

        private static void CloseExistingInstances()
        {
            var currentProcess = System.Diagnostics.Process.GetCurrentProcess();
            var existingProcesses = System.Diagnostics.Process.GetProcessesByName(currentProcess.ProcessName);

            foreach (var process in existingProcesses)
            {
                if (process.Id != currentProcess.Id)
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(3000);
                    }
                    catch { }
                }
                process.Dispose();
            }
        }

        private void LogDebug(string message)
        {
            try
            {
                var logPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "KeyboardLayoutFixer",
                    "debug.log"
                );
                var dir = Path.GetDirectoryName(logPath);
                if (dir != null) Directory.CreateDirectory(dir);

                var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                File.AppendAllText(logPath, $"[{timestamp}] {message}\n");
                System.Diagnostics.Debug.WriteLine($"[{timestamp}] {message}");
            }
            catch { }
        }
    }
}
