using System;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class StockInHistoryWindow : Window
    {
        public StockInHistoryWindow()
        {
            InitializeComponent();
            Loaded += (_, __) => Reload();
        }

        private void Reload()
        {
            try
            {
                var q = (SearchBox.Text ?? "").Trim();
                Grid.ItemsSource = Database.GetStockInHistory(q);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Geçmiş yüklenemedi:\n" + ex.Message, "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e) => Reload();
        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => Reload();

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is Database.StockInRow row)
            {
                var win = new StockInEditDialogWindow(row.Id) { Owner = this };
                if (win.ShowDialog() == true) Reload();
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is Database.StockInRow row)
            {
                if (MessageBox.Show($"Silinsin mi?\n{row.StockDate} - {row.ProductName} - {row.Quantity} {row.Unit}",
                                    "Onay", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    try
                    {
                        Database.DeleteStockIn(row.Id);
                        Reload();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Silinemedi:\n" + ex.Message);
                    }
                }
            }
        }
    }
}
