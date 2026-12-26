using System.Linq;
using System.Windows.Controls;

namespace BloodrusherLauncher;

public partial class MainWindow
{
    private void Shop()
        => PageContent.Children.Add(new ShopPageView(pageContext, shopPageViewModel, demoCheckoutService, demoLedgerService));

    private void OpenCheckout(string productId)
    {
        var window = new OrderCheckoutWindow(pageContext, demoCheckoutService, this, productId)
        {
            Owner = this
        };
        window.ShowDialog();
        RefreshShopAccountBalance();
    }

    private void OpenOrderHistory()
    {
        var window = new OrderCheckoutWindow(pageContext, demoCheckoutService, this)
        {
            Owner = this
        };
        window.ShowDialog();
        RefreshShopAccountBalance();
    }

    private void OpenCoinTopUp()
    {
        var window = new OrderCheckoutWindow(pageContext, demoCheckoutService, this, showCoinPackages: true)
        {
            Owner = this
        };
        window.ShowDialog();
        RefreshShopAccountBalance();
    }

    private void RefreshShopAccountBalance()
        => PageContent.Children.OfType<ShopPageView>().FirstOrDefault()?.RefreshAccountBalance();
}
