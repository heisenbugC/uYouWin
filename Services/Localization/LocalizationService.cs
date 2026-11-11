using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace uYouWin.Services.Localization
{
    public sealed partial class LocalizationService : INotifyPropertyChanged
    {
        private static readonly Dictionary<string, string[]> Translations = CreateTranslations();
        public static LocalizationService Instance { get; } = new LocalizationService();
        private string _currentLanguage = "en";

        private LocalizationService() { }
        public string CurrentLanguage { get { return _currentLanguage; } }
        public event PropertyChangedEventHandler PropertyChanged;

        private static Dictionary<string, string[]> CreateTranslations()
        {
            var entries = new Dictionary<string, string[]>(StringComparer.Ordinal);
            AddStaticTranslations(entries);
            AddSettingsTranslations(entries);
            AddDynamicTranslations(entries);
            return entries;
        }

        public static string NormalizeLanguage(string language)
        {
            if (string.Equals(language, "zh-Hans", StringComparison.OrdinalIgnoreCase)) return "zh-Hans";
            if (string.Equals(language, "zh-Hant", StringComparison.OrdinalIgnoreCase)) return "zh-Hant";
            return "en";
        }

        public void ApplyLanguage(string language)
        {
            string normalized = NormalizeLanguage(language);
            var dispatcher = Application.Current == null ? null : Application.Current.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.Invoke(() => ApplyLanguage(normalized));
                return;
            }
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(normalized);
            if (_currentLanguage == normalized) return;
            _currentLanguage = normalized;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        }

        public string Translate(string source)
        {
            if (source == null) return string.Empty;
            string[] values;
            if (_currentLanguage != "en" && Translations.TryGetValue(source, out values))
                return values[_currentLanguage == "zh-Hans" ? 0 : 1];
            return source;
        }

        public string Format(string source, params object[] arguments)
        {
            return string.Format(CultureInfo.CurrentCulture, Translate(source), arguments ?? new object[0]);
        }

        public void SetText(DependencyObject target, DependencyProperty property,
                            string source, params object[] arguments)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (property == null) throw new ArgumentNullException(nameof(property));
            Binding existingBinding = BindingOperations.GetBinding(target, property);
            var existingConverter = existingBinding == null ? null : existingBinding.Converter as TextConverter;
            if (existingBinding != null && ReferenceEquals(existingBinding.Source, Instance) &&
                existingConverter != null && existingConverter.Matches(source, arguments))
                return;
            BindingOperations.SetBinding(target, property, CreateBinding(source, arguments));
        }

        internal static Binding CreateBinding(string source, object[] arguments = null)
        {
            return new Binding(nameof(CurrentLanguage))
            {
                Source = Instance,
                Mode = BindingMode.OneWay,
                Converter = new TextConverter(source, arguments)
            };
        }

        private sealed class TextConverter : IValueConverter
        {
            private readonly string _source;
            private readonly object[] _arguments;
            public TextConverter(string source, object[] arguments)
            {
                _source = source;
                _arguments = arguments == null ? null : (object[])arguments.Clone();
            }
            public bool Matches(string source, object[] arguments)
            {
                if (!string.Equals(_source, source, StringComparison.Ordinal)) return false;
                int count = _arguments == null ? 0 : _arguments.Length;
                if (count != (arguments == null ? 0 : arguments.Length)) return false;
                for (int i = 0; i < count; i++)
                    if (!object.Equals(_arguments[i], arguments[i])) return false;
                return true;
            }
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return _arguments == null || _arguments.Length == 0
                    ? Instance.Translate(_source) : Instance.Format(_source, _arguments);
            }
            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }

        static partial void AddStaticTranslations(Dictionary<string, string[]> entries);
        static partial void AddSettingsTranslations(Dictionary<string, string[]> entries);
        static partial void AddDynamicTranslations(Dictionary<string, string[]> entries);
    }
}
