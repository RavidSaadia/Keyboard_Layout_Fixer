using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;

namespace KeyboardLayoutFixer.Services
{
    /// <summary>
    /// XAML shorthand for localized text: Text="{l:Tr Settings.Save}".
    /// Binds to Loc.Current.Language (Avalonia doesn't refresh indexer bindings on change)
    /// and looks the key up whenever the language changes.
    /// </summary>
    public class TrExtension : MarkupExtension
    {
        public TrExtension() { }
        public TrExtension(string key) => Key = key;

        public string Key { get; set; } = "";

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            string key = Key;
            return new Binding(nameof(Loc.Language))
            {
                Source = Loc.Current,
                Mode = BindingMode.OneWay,
                Converter = new FuncValueConverter<string, string>(_ => Loc.Current[key])
            };
        }
    }
}
