using System.Windows.Controls;
using Bloodrusher.Application.Commerce;
using Bloodrusher.Application.Features;

namespace BloodrusherLauncher;

public partial class MainWindow
{
    private void Shop()
        => PageContent.Children.Add(new ShopPageView(pageContext, shopPageViewModel, demoCheckoutService));
}

    private void OpenCheckout(string productId)
    {
        var window = new OrderCheckoutWindow(pageContext, demoCheckoutService, productId, this)
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void OpenOrderHistory()
    {
        var window = new OrderCheckoutWindow(pageContext, demoCheckoutService, null, this, showHistory: true)
        {
            Owner = this
        };
        window.ShowDialog();
    }
