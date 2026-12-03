using Avalonia.Controls;
using KeyboardLayoutFixer.Services;
using MsBox.Avalonia;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Models;
using Icon = MsBox.Avalonia.Enums.Icon;

namespace KeyboardLayoutFixer.Views
{
    /// <summary>
    /// Message boxes in the current UI language (localized title, text and OK button).
    /// </summary>
    public static class Dialogs
    {
        public static Task ShowAsync(string title, string message, Icon icon, Window? owner = null)
        {
            var box = MessageBoxManager.GetMessageBoxCustom(new MessageBoxCustomParams
            {
                ContentTitle = title,
                ContentMessage = message,
                Icon = icon,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ButtonDefinitions = new[]
                {
                    new ButtonDefinition { Name = Loc.Get("Common.Ok"), IsDefault = true, IsCancel = true }
                }
            });

            return owner != null ? box.ShowWindowDialogAsync(owner) : box.ShowAsync();
        }
    }
}
