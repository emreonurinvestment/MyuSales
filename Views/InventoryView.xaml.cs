using System;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class InventoryView : UserControl
    {
        public InventoryView()
        {
            InitializeComponent();
            Loaded += (_, __) => Reload();
        }

        private void Reload()
        {
            try
            {
                var q = (SearchBox.Text ?? "").Trim();
                var rows = Database.GetInventory(q, onlyActive: true);
                Grid.ItemsSource = rows;
                SummaryList.ItemsSource = rows;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Envanter yüklenemedi:\n" + ex.Message, "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => Reload();

        private void AddStockIn_Click(object sender, RoutedEventArgs e)
        {
            var win = new StockInDialogWindow() { Owner = Application.Current.MainWindow };
            if (win.ShowDialog() == true) Reload();
        }

        private void OpenHistory_Click(object sender, RoutedEventArgs e)
        {
            var w = new StockInHistoryWindow() { Owner = Application.Current.MainWindow };
            w.ShowDialog();
            Reload();
        }
    }
}
