using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace TwentyFourSeven.Windows;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("pt-PT");
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("pt-PT");
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("pt-PT")));
        BrandTheme.Apply(null);
        base.OnStartup(e);
    }
}
