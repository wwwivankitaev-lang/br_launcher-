using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Effects;

namespace BloodrusherLauncher;

public partial class MainWindow
{
    private void Shop()
        => PageContent.Children.Add(new ShopPageView(pageContext, shopPageViewModel, demoCheckoutService, demoLedgerService));

    private void ShowCheckoutPanel(OrderCheckoutWindow panel)
    {
        if (CheckoutOverlay.Children.Count > 1)
        {
            if (CheckoutOverlay.Children[1] is OrderCheckoutWindow previous)
                previous.CloseRequested -= CloseCheckoutPanel;
            CheckoutOverlay.Children.RemoveAt(1);
        }

        panel.CloseRequested += CloseCheckoutPanel;
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.VerticalAlignment = VerticalAlignment.Center;
        panel.Margin = new Thickness(18);
        CheckoutOverlay.Children.Add(panel);
        CheckoutOverlay.Visibility = Visibility.Visible;
        CheckoutOverlay.IsHitTestVisible = true;
        LauncherViewbox.Effect = new BlurEffect { Radius = 9 };
    }

    private void CloseCheckoutPanel()
    {
        if (CheckoutOverlay.Children.Count > 1)
        {
            if (CheckoutOverlay.Children[1] is OrderCheckoutWindow panel)
                panel.CloseRequested -= CloseCheckoutPanel;
            CheckoutOverlay.Children.RemoveAt(1);
        }

        CheckoutOverlay.Visibility = Visibility.Collapsed;
        CheckoutOverlay.IsHitTestVisible = false;
        LauncherViewbox.Effect = null;
        RefreshShopAccountBalance();
    }

    private void OpenCheckout(string productId)
        => ShowCheckoutPanel(new OrderCheckoutWindow(pageContext, demoCheckoutService, productId));

    private void OpenOrderHistory()
        => ShowCheckoutPanel(new OrderCheckoutWindow(pageContext, demoCheckoutService));

    private void OpenCoinTopUp()
        => ShowCheckoutPanel(new OrderCheckoutWindow(pageContext, demoCheckoutService, showCoinPackages: true));

    private void RefreshShopAccountBalance()
        => PageContent.Children.OfType<ShopPageView>().FirstOrDefault()?.RefreshAccountBalance();
}
