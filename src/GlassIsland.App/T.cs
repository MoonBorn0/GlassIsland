using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using GlassIsland.Core;
using Binding = System.Windows.Data.Binding;

namespace GlassIsland.App;

/// <summary>XAML'de çevrilen metin: <c>{local:T 'Dosya rafı'}</c>. Dil değişince kendiliğinden yenilenir.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class T(string text) : MarkupExtension
{
    static readonly Source Current = new();

    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(Source.Version)) { Source = Current, Mode = BindingMode.OneWay, Converter = Translate.Instance, ConverterParameter = text }
            .ProvideValue(services);

    sealed class Source : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public int Version { get; private set; }

        public Source() => Lang.Changed += () =>
        {
            Version++;
            PropertyChanged?.Invoke(this, new(nameof(Version)));
        };
    }

    sealed class Translate : IValueConverter
    {
        public static readonly Translate Instance = new();
        public object Convert(object value, Type type, object parameter, CultureInfo culture) => Lang.T((string)parameter);
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
