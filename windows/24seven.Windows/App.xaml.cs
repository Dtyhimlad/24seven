using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

namespace TwentyFourSeven.Windows;

public partial class App : Application
{
    // Inno Setup detects the running app even when minimized to the tray.
    private readonly Mutex installerGuard = new(false, @"Local\24seven.Windows.Preview.Running");

    protected override void OnExit(ExitEventArgs e)
    {
        installerGuard.Dispose();
        base.OnExit(e);
    }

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
