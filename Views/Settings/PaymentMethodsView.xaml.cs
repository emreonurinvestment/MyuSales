using System;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views.Settings
{
    public partial class PaymentMethodsView : UserControl
    {
        public PaymentMethodsView()
        {
            InitializeComponent();
            Loaded += (_, __) => Reload();
        }

        private void Reload()
        {
            grid.ItemsSource = Database.GetPaymentMethods(txtSearch.Text?.Trim(), onlyActive:false);
        }

        private void Search_Changed(object sender, TextChangedEventArgs e) => Reload();

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var name = Microsoft.VisualBasic.Interaction.InputBox("Ödeme yöntemi adı:", "Yeni Ödeme Yöntemi");
            if (!string.IsNullOrWhiteSpace(name))
            {
                try { Database.AddPaymentMethod(name); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
                Reload();
            }
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.PaymentMethodRow row)
            {
                var name = Microsoft.VisualBasic.Interaction.InputBox("Yeni adı girin:", "Ödeme Yöntemini Düzenle", row.Name);
                if (!string.IsNullOrWhiteSpace(name) && name.Trim().ToLowerInvariant() != row.Name.ToLowerInvariant())
                {
                    try { Database.UpdatePaymentMethod(row.Id, name.Trim()); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    Reload();
                }
            }
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.PaymentMethodRow row)
            {
                try { Database.SetPaymentMethodActive(row.Id, !row.IsActive); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
                Reload();
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.PaymentMethodRow row)
            {
                if (MessageBox.Show($"'{row.Name}' silinsin mi?", "Onay", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    try
                    {
                        if (Database.DeletePaymentMethod(row.Id, out var reason))
                        {
                            Reload();
                        }
                        else
                        {
                            MessageBox.Show(reason, "Silinemedi", MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }
                    catch (Exception ex) { MessageBox.Show("Silme hatası:\n" + ex.Message, "Hata", MessageBoxButton.OK, MessageBoxImage.Error); }
                }
            }
        }
    }
}
