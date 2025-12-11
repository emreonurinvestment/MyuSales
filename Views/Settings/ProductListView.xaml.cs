using System;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views.Settings
{
    public partial class ProductListView : UserControl
    {
        public ProductListView()
        {
            InitializeComponent();
            Loaded += (_, __) => Reload();
        }

        private void Reload()
        {
            grid.ItemsSource = Database.GetProducts(txtSearch.Text?.Trim(), onlyActive: false);
        }

        private void Search_Changed(object sender, TextChangedEventArgs e) => Reload();

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var win = new ProductDialogWindow() { Owner = Application.Current.MainWindow };
            if (win.ShowDialog() == true) Reload();
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.ProductRow row)
            {
                var win = new ProductDialogWindow(row) { Owner = Application.Current.MainWindow };
                if (win.ShowDialog() == true) Reload();
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.ProductRow row)
            {
                if (MessageBox.Show($"'{row.Name}' kalıcı olarak silinsin mi?",
                                    "Onay", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                try
                {
                    if (Database.TryDeleteProductPermanent(row.Id, out var reason))
                    {
                        Reload(); // başarıyla silindi
                    }
                    else
                    {
                        MessageBox.Show(reason, "Silinemedi",
                                        MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Silme hatası:\n" + ex.Message, "Hata",
                                    MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
