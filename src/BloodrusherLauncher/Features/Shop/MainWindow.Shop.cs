using System.Windows.Controls;

namespace BloodrusherLauncher;

public partial class MainWindow
{
    private void Shop()
        => PageContent.Children.Add(new ShopPageView(pageContext, shopPageViewModel, demoCheckoutService));

    private void OpenCheckout(string productId)
    {
        var window = new OrderCheckoutWindow(pageContext, demoCheckoutService, this, productId)
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void OpenOrderHistory()
    {
        var window = new OrderCheckoutWindow(pageContext, demoCheckoutService, this)
        {
            Owner = this
        };
        window.ShowDialog();
    }
}
