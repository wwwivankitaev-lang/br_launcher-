using System.Windows.Controls;
using Bloodrusher.Application.Demo;

namespace BloodrusherLauncher;

public partial class MainWindow
{
    private void Account()
        => PageContent.Children.Add(new AccountPageView(pageContext, demoLedgerService, accountPageViewModel));
}
