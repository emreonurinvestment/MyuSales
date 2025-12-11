using System;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

#nullable disable
namespace MyuSales.Views.Settings
{
    public partial class SuppliersView : UserControl
    {
        public SuppliersView()
        {
            InitializeComponent();
            Loaded += (_, __) => Reload();
        }

        private void Reload()
        {
            var list = Database.GetSuppliers(txtSearch.Text);
            gridSuppliers.ItemsSource = list;
        }

        private void Search_Changed(object sender, TextChangedEventArgs e) => Reload();

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var name = Microsoft.VisualBasic.Interaction.InputBox("Tedarikçi adı:", "Yeni Tedarikçi");
            if (!string.IsNullOrWhiteSpace(name))
            {
                try { Database.AddSupplier(name.Trim()); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
                Reload();
            }
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (gridSuppliers.SelectedItem is Database.SupplierRow row)
            {
                var name = Microsoft.VisualBasic.Interaction.InputBox("Yeni adı girin:", "Tedarikçi Düzenle", row.Name);
                if (!string.IsNullOrWhiteSpace(name) && name.Trim() != row.Name)
                {
                    try { Database.UpdateSupplier(row.Id, name.Trim()); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    Reload();
                }
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (gridSuppliers.SelectedItem is Database.SupplierRow row)
            {
                var usage = Database.CountSupplierUsage(row.Id);
                if (usage > 0)
                {
                    MessageBox.Show($"Bu tedarikçi {usage} kayıt tarafından kullanılıyor, silinemez.");
                    return;
                }
                if (MessageBox.Show("Silmek istediğinize emin misiniz?", "Onay", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    if (!Database.DeleteSupplier(row.Id))
                        MessageBox.Show("Silinemedi.");
                    Reload();
                }
            }
        }

    }
}