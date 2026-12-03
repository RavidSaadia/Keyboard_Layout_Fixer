using Avalonia.Controls;
using Avalonia.Data;
using KeyboardLayoutFixer.Services;
using Xunit;

namespace KeyboardLayoutFixer.Tests
{
    public class TrBindingTests
    {
        [Fact]
        public void TrBinding_FollowsLanguageSwitch()
        {
            try
            {
                Loc.Current.SetLanguage(Loc.English);
                var text = new TextBlock();
                text.Bind(TextBlock.TextProperty, (IBinding)new TrExtension("Settings.Save").ProvideValue(null!));
                Assert.Equal("Save", text.Text);

                Loc.Current.SetLanguage(Loc.Hebrew);
                Assert.Equal(Strings.He["Settings.Save"], text.Text);
            }
            finally
            {
                Loc.Current.SetLanguage(Loc.English);
            }
        }
    }
}
