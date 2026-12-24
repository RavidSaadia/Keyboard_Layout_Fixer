using KeyboardLayoutFixer.Models;
using KeyboardLayoutFixer.Services;
using Xunit;

namespace KeyboardLayoutFixer.Tests
{
    public class LaunchShortcutTests
    {
        [Theory]
        [InlineData("K", true)]
        [InlineData("A", true)]
        [InlineData("0", true)]
        [InlineData("9", true)]
        [InlineData("k", false)]
        [InlineData("KK", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        [InlineData("F1", false)]
        [InlineData("א", false)]
        public void IsValidKey_AcceptsOneLetterOrDigit(string? key, bool expected)
        {
            Assert.Equal(expected, LaunchShortcut.IsValidKey(key));
        }

        [Fact]
        public void Defaults_AreOnWithCtrlAltK()
        {
            var settings = new AppSettings();
            Assert.True(settings.LaunchHotkeyEnabled);
            Assert.Equal("K", settings.LaunchHotkeyKey);
        }

        [Fact]
        public void Validate_ResetsAnInvalidKeyToTheDefault()
        {
            var settings = new AppSettings { LaunchHotkeyKey = "bad" };
            settings.Validate();
            Assert.Equal(LaunchShortcut.DefaultKey, settings.LaunchHotkeyKey);
        }
    }
}
