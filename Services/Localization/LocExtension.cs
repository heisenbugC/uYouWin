using System;
using System.Windows.Markup;

namespace uYouWin.Services.Localization
{
    [MarkupExtensionReturnType(typeof(object))]
    public sealed class LocExtension : MarkupExtension
    {
        public LocExtension() { }
        public LocExtension(string source) { Source = source; }
        public string Source { get; set; }
        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            return LocalizationService.CreateBinding(Source).ProvideValue(serviceProvider);
        }
    }
}
