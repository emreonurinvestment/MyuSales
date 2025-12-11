using System;                                  // <-- EVENT için gerekli
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class OrdersView : UserControl
    {
        public OrdersView()
        {
            InitializeComponent();
            ReloadAfterChange();
        }

        public void ReloadAfterChange()
        {
            Grid.ItemsSource = Database.GetSales(SearchBox.Text?.Trim() ?? "");
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ReloadAfterChange();
        }

        private void Grid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (Grid.SelectedItem is Database.SaleRow row)
            {
                var win = new TransactionWindow(row.SaleId) { Owner = Application.Current.MainWindow };

                // >>> CANLI YENİLEME: pencere açıkken ödeme/teslimat eklenince
                win.Changed += _ => Dispatcher.Invoke(ReloadAfterChange);

                // Kapandıktan sonra da (DialogResult == true ise) yedek yenile
                if (win.ShowDialog() == true) ReloadAfterChange();
            }
        }

        private void NewOrder_Click(object sender, RoutedEventArgs e)
        {
            var win = new AddOrderWindow() { Owner = Application.Current.MainWindow };
            if (win.ShowDialog() == true) ReloadAfterChange();
        }

        private void DeleteSale_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            var row = Grid?.SelectedItem as MyuSales.Data.Database.SaleRow;
            if (row == null) return;

            var r1 = System.Windows.MessageBox.Show("Bu satışı silmek istediğine emin misin?", "Onay 1/2",
                                     System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
            if (r1 != System.Windows.MessageBoxResult.Yes) return;

            var r2 = System.Windows.MessageBox.Show("DİKKAT: Bu satışa ait ÖDEMELER ve TESLİMATLAR da SİLİNECEK!\n(Müşteri bilgisi korunacaktır)\nDevam edilsin mi?",
                                     "Onay 2/2", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
            if (r2 != System.Windows.MessageBoxResult.Yes) return;

            if (MyuSales.Data.Database.DeleteSaleHard(row.SaleId, out var reason))
            {
                try { ReloadAfterChange(); } catch {}
            }
            else
            {
                System.Windows.MessageBox.Show(reason, "Silinemedi", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
        }

        private void ShowDetails_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is Database.SaleRow saleRow)
            {
                // Butonun bulunduğu DataGridRow'u bul
                var dataGridRow = FindParent<DataGridRow>(button);
                if (dataGridRow != null)
                {
                    // RowDetailsVisibility'yi toggle et
                    if (dataGridRow.DetailsVisibility == Visibility.Visible)
                    {
                        dataGridRow.DetailsVisibility = Visibility.Collapsed;
                        // İkonu güncelle: kapalı durum için ▶
                        if (button.Content is TextBlock textBlock)
                        {
                            textBlock.Text = "▶";
                        }
                    }
                    else
                    {
                        dataGridRow.DetailsVisibility = Visibility.Visible;
                        // İkonu güncelle: açık durum için ▼
                        if (button.Content is TextBlock textBlock)
                        {
                            textBlock.Text = "▼";
                        }
                    }
                }
            }
        }

        private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            if (child == null) return null;
            
            DependencyObject parent = VisualTreeHelper.GetParent(child);
            while (parent != null)
            {
                if (parent is T parentOfType)
                {
                    return parentOfType;
                }
                parent = VisualTreeHelper.GetParent(parent);
            }
            return null;
        }
}
}
