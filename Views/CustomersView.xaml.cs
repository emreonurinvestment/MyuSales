using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class CustomersView : UserControl
    {
        public CustomersView()
        {
            InitializeComponent();
            Reload();
        }

        private void Reload()
        {
            try
            {
                var search = SearchBox.Text?.Trim() ?? "";
                var customers = Database.GetCustomers(string.IsNullOrWhiteSpace(search) ? null : search);
                
                // Telefon numaralarını formatla
                foreach (var customer in customers)
                {
                    if (!string.IsNullOrWhiteSpace(customer.Phone))
                    {
                        customer.Phone = Database.FormatPhoneNumber(customer.Phone);
                    }
                }
                
                Grid.ItemsSource = customers;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Müşteriler yüklenirken hata oluştu:\n" + ex.Message, "Hata", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            Reload();
        }

        private void NewCustomer_Click(object sender, RoutedEventArgs e)
        {
            var win = new CustomerEditDialogWindow() { Owner = Application.Current.MainWindow };
            if (win.ShowDialog() == true)
            {
                Reload();
            }
        }

        private void EditCustomer_Click(object sender, RoutedEventArgs e)
        {
            if (Grid.SelectedItem is Database.CustomerRow customer)
            {
                var win = new CustomerEditDialogWindow(customer.Id) { Owner = Application.Current.MainWindow };
                if (win.ShowDialog() == true)
                {
                    Reload();
                }
            }
            else
            {
                MessageBox.Show("Lütfen düzenlemek için bir müşteri seçiniz.", "Uyarı", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void DeleteCustomer_Click(object sender, RoutedEventArgs e)
        {
            if (Grid.SelectedItem is Database.CustomerRow customer)
            {
                var result = MessageBox.Show(
                    $"'{customer.Name}' müşterisini silmek istediğinize emin misiniz?",
                    "Müşteri Sil",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    if (Database.DeleteCustomer(customer.Id, out var reason))
                    {
                        MessageBox.Show("Müşteri başarıyla silindi.", "Bilgi", 
                            MessageBoxButton.OK, MessageBoxImage.Information);
                        Reload();
                    }
                    else
                    {
                        MessageBox.Show(reason, "Silinemedi", 
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            }
            else
            {
                MessageBox.Show("Lütfen silmek için bir müşteri seçiniz.", "Uyarı", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Grid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            EditCustomer_Click(sender, e);
        }
    }
}
