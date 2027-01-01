using System;
using System.Windows.Data;
using System.Windows.Markup;
using AnimeGamesLauncher.Core;

namespace AnimeGamesLauncher.UI
{
    /// <summary>
    /// XAML markup extension: {ui:Loc Card_Location} binds to the localized string for the current
    /// language (Bahasa Melayu by default, English when selected) and refreshes live when it changes.
    /// </summary>
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class LocExtension : MarkupExtension
    {
        public LocExtension()
        {
        }

        public LocExtension(string key)
        {
            Key = key;
        }

        [ConstructorArgument("key")]
        public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            Binding binding = new Binding("[" + Key + "]");
            binding.Source = Loc.Current;
            binding.Mode = BindingMode.OneWay;
            return binding.ProvideValue(serviceProvider);
        }
    }
}
