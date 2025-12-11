using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using MyuSales.Views;
using MyuSales.Views.Reports;
using MyuSales.Views.Settings;

namespace MyuSales
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            // Açılışta ana sayfa
            MainContent.Content = new HomeView();
            // Logo yükleme
            Loaded += MainWindow_Loaded;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // SVG görseli için BitmapImage kullanarak yüklemeyi deniyoruz
                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri("", UriKind.Absolute);
                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.EndInit();
            }
            catch
            {
            }
        }

        // Sayfa içi gezinme yardımcıları
        public void NavigateTo(UserControl view) => MainContent.Content = view;
        public void ShowAdminPanel() => NavigateTo(new AdminPanelView());

        // Sol menü navigation
        private void Nav_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string tag)
            {
                switch (tag)
                {
                    case "Home":
                        NavigateTo(new HomeView());
                        break;
                    case "Orders":
                        NavigateTo(new OrdersView());
                        break;
                    case "Customers":
                        NavigateTo(new CustomersView());
                        break;
                    case "PendingPayments":
                        NavigateTo(new PendingPaymentsView());
                        break;
                    case "PendingDeliveries":
                        NavigateTo(new PendingDeliveriesView());
                        break;
                    case "Expenses":
                        NavigateTo(new ExpensesView());
                        break;
                    case "Products":
                        NavigateTo(new ProductListView());
                        break;
                    case "Backup":
                        NavigateTo(new BackupView());
                        break;
                    case "AdminPanel":
                        ShowAdminPanel();
                        break;
                    case "CustomerStatsReport":
                        NavigateTo(new CustomerStatsReportView());
                        break;
                    case "TopProductsReport":
                        NavigateTo(new TopProductsReportView());
                        break;
                    case "MonthlyTrendReport":
                        NavigateTo(new MonthlyTrendReportView());
                        break;
                    case "DailySummaryReport":
                        NavigateTo(new DailySummaryReportView());
                        break;
                    case "ProductStatsReport":
                        NavigateTo(new ProductStatsReportView());
                        break;
                }
            }
        }

        // Ayarlar alt menüsü hover
        private void SettingsContainer_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
            => SettingsSubMenu.Visibility = Visibility.Visible;

        private void SettingsContainer_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
            => SettingsSubMenu.Visibility = Visibility.Collapsed;

        // Siparişler alt menüsü hover
        private void OrdersContainer_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
            => OrdersSubMenu.Visibility = Visibility.Visible;

        private void OrdersContainer_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
            => OrdersSubMenu.Visibility = Visibility.Collapsed;

        // Raporlar alt menüsü hover
        private void ReportsContainer_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
            => ReportsSubMenu.Visibility = Visibility.Visible;

        private void ReportsContainer_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
            => ReportsSubMenu.Visibility = Visibility.Collapsed;

        // Alt menü butonu ile admin panel aç
        private void OpenAdminPanel_FromNav(object sender, RoutedEventArgs e)
            => ShowAdminPanel();

        
        private void AppyLink_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://mehmetyunusustura.com.tr",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Link açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
