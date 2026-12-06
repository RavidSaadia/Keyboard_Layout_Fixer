using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using KeyboardLayoutFixer.Services;

namespace KeyboardLayoutFixer.Views
{
    public enum DialogKind { Info, Success, Warning, Error }

    /// <summary>
    /// The app's message box: brand title bar, a colored round icon, headline, message, OK,
    /// and optionally one extra button that opens a link.
    /// </summary>
    public partial class MessageWindow : Window
    {
        private static readonly Dictionary<DialogKind, string> Colors = new()
        {
            [DialogKind.Info] = "#2F6FED",
            [DialogKind.Success] = "#1FA971",
            [DialogKind.Warning] = "#F5A524",
            [DialogKind.Error] = "#EB002C",
        };

        private readonly string? _actionUrl;

        public MessageWindow() : this("", "", DialogKind.Info) { }

        public MessageWindow(string title, string message, DialogKind kind,
                             string? actionLabel = null, string? actionUrl = null)
        {
            InitializeComponent();
            Title = title;
            HeadlineText.Text = title;
            MessageText.Text = message;

            var color = Color.Parse(Colors[kind]);
            IconCircle.Background = new SolidColorBrush(color);
            IconCircle.BoxShadow = BoxShadows.Parse($"0 6 16 0 #55{Colors[kind][1..]}");
            IconHalo.Fill = new SolidColorBrush(Color.FromArgb(0x22, color.R, color.G, color.B));
            Control glyph = kind switch
            {
                DialogKind.Success => SuccessGlyph,
                DialogKind.Warning => WarningGlyph,
                DialogKind.Error => ErrorGlyph,
                _ => InfoGlyph,
            };
            glyph.IsVisible = true;

            if (actionLabel != null && actionUrl != null)
            {
                _actionUrl = actionUrl;
                ActionButton.Content = actionLabel;
                ActionButton.IsVisible = true;
            }

            KeyDown += (_, e) =>
            {
                if (e.Key is Key.Escape or Key.Enter) Close();
            };
            Opened += (_, _) => OkButton.Focus();
        }

        private void ActionButton_Click(object? sender, RoutedEventArgs e)
        {
            if (_actionUrl != null) FeedbackService.Open(_actionUrl);
            Close();
        }

        private void OkButton_Click(object? sender, RoutedEventArgs e) => Close();

        private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        }
    }
}
