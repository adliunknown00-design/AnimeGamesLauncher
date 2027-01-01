using System;
using AnimeGamesLauncher.Core;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace AnimeGamesLauncher.Linux.UI
{
    /// <summary>
    /// XAML markup extension: {ui:Loc Card_Location} binds to the localized string for the current
    /// language (Bahasa Melayu by default, English when selected) and refreshes live when it changes.
    /// </summary>
    public sealed class LocExtension : MarkupExtension
    {
        public LocExtension()
        {
        }

        public LocExtension(string key)
        {
            Key = key;
        }

        public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            Binding binding = new Binding("[" + Key + "]");
            binding.Source = Loc.Current;
            binding.Mode = BindingMode.OneWay;
            return binding;
        }
    }
}
