using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class PendingDeliveriesView : UserControl
    {
        public PendingDeliveriesView()
        {
            InitializeComponent();
            ReloadAfterChange();
        }

        public void ReloadAfterChange()
        {
            try
            {
                string? fromDate = null;
                string? toDate = null;
                
                if (DpFrom.SelectedDate.HasValue)
                    fromDate = DpFrom.SelectedDate.Value.ToString("yyyy-MM-dd");
                
                if (DpTo.SelectedDate.HasValue)
                    toDate = DpTo.SelectedDate.Value.ToString("yyyy-MM-dd");

                var customerSearch = TxtCustomer?.Text?.Trim();
                var productSearch = TxtProduct?.Text?.Trim();

                double? minQuantity = null;
                double? maxQuantity = null;

                if (!string.IsNullOrWhiteSpace(TxtMinQuantity?.Text))
                {
                    if (double.TryParse(TxtMinQuantity.Text.Trim(), out var min))
                        minQuantity = min;
                }

                if (!string.IsNullOrWhiteSpace(TxtMaxQuantity?.Text))
                {
                    if (double.TryParse(TxtMaxQuantity.Text.Trim(), out var max))
                        maxQuantity = max;
                }

                var sales = Database.GetSalesWithPendingDeliveries(
                    fromDate: fromDate,
                    toDate: toDate,
                    customerSearch: customerSearch,
                    productSearch: productSearch,
                    minRemainingQuantity: minQuantity,
                    maxRemainingQuantity: maxQuantity
                );

                Grid.ItemsSource = sales;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Veriler yüklenirken hata oluştu:\n" + ex.Message, "Hata", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DateFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            ReloadAfterChange();
        }

        private void Filter_Changed(object sender, TextChangedEventArgs e)
        {
            ReloadAfterChange();
        }

        private void QuickFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                var sel = (CboQuick.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(sel)) return;

                var today = DateTime.Today;
                DateTime? from = null;

                switch (sel)
                {
                    case "1 hafta":
                        from = today.AddDays(-7);
                        break;
                    case "1 ay":
                        from = today.AddMonths(-1);
                        break;
                    case "3 ay":
                        from = today.AddMonths(-3);
                        break;
                    case "1 yıl":
                        from = today.AddYears(-1);
                        break;
                    case "tümü":
                        from = null;
                        break;
                }

                DpFrom.SelectedDate = from;
                DpTo.SelectedDate = today;

                ReloadAfterChange();
            }
            catch { }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            ReloadAfterChange();
        }

        private void Grid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (Grid.SelectedItem is Database.SaleRow row)
            {
                var win = new TransactionWindow(row.SaleId) { Owner = Application.Current.MainWindow };
                win.Changed += _ => Dispatcher.Invoke(ReloadAfterChange);
                if (win.ShowDialog() == true) ReloadAfterChange();
            }
        }
    }
}
