using Avalonia;
using Avalonia.Controls;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using KeyboardLayoutFixer.Services;

namespace KeyboardLayoutFixer.Views
{
    /// <summary>
    /// Rate (1-5 stars), suggest, and share. In prompt mode it's the one-time "Enjoying the app?" note:
    /// it opens in the corner without taking focus from what the user is typing in.
    /// </summary>
    public partial class FeedbackWindow : Window
    {
        private static readonly IBrush StarOn = new SolidColorBrush(Color.Parse("#FFB400"));
        private static readonly IBrush StarOff = new SolidColorBrush(Color.Parse("#D5DBE6"));

        private int _rating;
        private bool _sending;
        private int _copiedStamp;

        /// <summary>The user sent feedback (from the app or the browser fallback).</summary>
        public bool WasSent { get; private set; }

        /// <summary>The user chose "Don't ask again" (prompt mode only).</summary>
        public bool NeverAsk { get; private set; }

        public FeedbackWindow() : this(promptMode: false) { }

        public FeedbackWindow(bool promptMode)
        {
            InitializeComponent();

            if (promptMode)
            {
                HeadlineText.Text = Loc.Get("Feedback.PromptHeadline");
                CloseFooterButton.Content = Loc.Get("Feedback.NotNow");
                NeverButton.IsVisible = true;
                Topmost = true;
                ShowActivated = false;
                WindowStartupLocation = WindowStartupLocation.Manual;
                Opened += (_, _) => MoveToCorner();
            }

            PaintStars(0);
        }

        /// <summary>Bottom corner of the work area (above the taskbar), like a notification.</summary>
        private void MoveToCorner()
        {
            var screen = Screens.Primary;
            if (screen == null) return;
            var area = screen.WorkingArea;
            double scale = screen.Scaling;
            var size = PixelSize.FromSize(Bounds.Size, scale);
            int x = Loc.Current.IsHebrew ? area.X : area.Right - size.Width;
            Position = new PixelPoint(x, area.Bottom - size.Height);
        }

        // --- Stars ---

        private IEnumerable<(int Value, Path Star)> Stars() =>
            StarsRow.Children.OfType<Button>()
                .Select(b => (int.Parse((string)b.Tag!), (Path)b.Content!));

        private void PaintStars(int upTo)
        {
            foreach (var (value, star) in Stars())
                star.Fill = value <= upTo ? StarOn : StarOff;
            StarLabel.Text = Loc.Get($"Feedback.Star{upTo}");
        }

        private void Star_PointerEntered(object? sender, PointerEventArgs e)
        {
            if (sender is Button { Tag: string tag }) PaintStars(int.Parse(tag));
        }

        private void StarsRow_PointerExited(object? sender, PointerEventArgs e) => PaintStars(_rating);

        private void Star_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string tag }) return;
            _rating = int.Parse(tag);
            PaintStars(_rating);
            UpdateSendButton();
        }

        private void SuggestionBox_TextChanged(object? sender, TextChangedEventArgs e) => UpdateSendButton();

        private void UpdateSendButton() =>
            SendButton.IsEnabled = !_sending && (_rating > 0 || !string.IsNullOrWhiteSpace(SuggestionBox.Text));

        // --- Send ---

        private async void SendButton_Click(object? sender, RoutedEventArgs e)
        {
            string suggestion = SuggestionBox.Text ?? "";
            string version = App.AppVersion;
            string language = Loc.Current.Language;

            var form = FeedbackService.Form;
            if (form == null)
            {
                // No form set up yet: finish in a pre-filled GitHub issue
                FeedbackService.Open(FeedbackService.GitHubIssueUrl(_rating, suggestion, version));
                ShowThanks(Loc.Get("Feedback.OpenedGitHub"));
                return;
            }

            _sending = true;
            UpdateSendButton();
            SendButton.Content = Loc.Get("Feedback.Sending");
            StatusText.IsVisible = false;

            bool ok = await FeedbackService.SubmitAsync(form, _rating, suggestion, version, language);

            _sending = false;
            SendButton.Content = Loc.Get("Feedback.Send");
            UpdateSendButton();

            if (ok)
            {
                ShowThanks(Loc.Get("Feedback.ThanksBody"));
            }
            else
            {
                // Offline or blocked: the form in the browser, with the answers filled in
                FeedbackService.Open(form.PrefilledUrl(_rating, suggestion, version, language));
                ShowThanks(Loc.Get("Feedback.SendFailed"));
            }
        }

        private void ShowThanks(string message)
        {
            WasSent = true;
            FormPanel.IsVisible = false;
            ThanksPanel.IsVisible = true;
            ThanksText.Text = message;
            NeverButton.IsVisible = false;
            CloseFooterButton.Content = Loc.Get("Common.Close");
        }

        // --- Share ---

        private async void CopyLink_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (Clipboard != null)
                    await Clipboard.SetTextAsync(FeedbackService.ShareUrl);
            }
            catch { return; }

            int stamp = ++_copiedStamp;
            CopyLinkButton.Content = Loc.Get("Feedback.Copied");
            await Task.Delay(2000);
            if (stamp == _copiedStamp)
                CopyLinkButton.Content = Loc.Get("Feedback.CopyLink");
        }

        private void WhatsApp_Click(object? sender, RoutedEventArgs e) => FeedbackService.Open(FeedbackService.WhatsAppUrl);

        private void Email_Click(object? sender, RoutedEventArgs e) => FeedbackService.Open(FeedbackService.EmailUrl);

        // --- Window ---

        private void NeverButton_Click(object? sender, RoutedEventArgs e)
        {
            NeverAsk = true;
            Close();
        }

        private void CloseButton_Click(object? sender, RoutedEventArgs e) => Close();

        private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        }
    }
}
