using Avalonia.Controls;

namespace KeyboardLayoutFixer.Views
{
    /// <summary>
    /// Message boxes in the app's design and the current UI language.
    /// </summary>
    public static class Dialogs
    {
        /// <summary>
        /// Shows a message and completes when it's closed. With an owner it's modal and centered on it.
        /// actionLabel/actionUrl add a second button that opens the link.
        /// </summary>
        public static Task ShowAsync(string title, string message, DialogKind kind, Window? owner = null,
                                     string? actionLabel = null, string? actionUrl = null)
        {
            var window = new MessageWindow(title, message, kind, actionLabel, actionUrl);

            if (owner is { IsVisible: true })
            {
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                return window.ShowDialog(owner);
            }

            var closed = new TaskCompletionSource();
            window.Closed += (_, _) => closed.TrySetResult();
            window.Show();
            window.Activate();
            return closed.Task;
        }
    }
}
