using System;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views.Settings
{
    public partial class MaterialTypesView : UserControl
    {
        public MaterialTypesView()
        {
            InitializeComponent();
            Loaded += (_, __) => Reload();
        }

        private void Reload()
        {
            grid.ItemsSource = Database.GetMaterialTypes(txtSearch.Text, false);
        }

        private void Search_Changed(object sender, TextChangedEventArgs e) => Reload();

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var name = Microsoft.VisualBasic.Interaction.InputBox("Materyal türü adı:", "Yeni Materyal Türü");
            if (!string.IsNullOrWhiteSpace(name))
            {
                try { Database.AddMaterialType(name.Trim()); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
                Reload();
            }
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.MaterialTypeRow row)
            {
                var name = Microsoft.VisualBasic.Interaction.InputBox("Yeni adı girin:", "Materyal Türünü Düzenle", row.Name);
                if (!string.IsNullOrWhiteSpace(name) && name.Trim() != row.Name)
                {
                    try { Database.UpdateMaterialType(row.Id, name.Trim()); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    Reload();
                }
            }
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.MaterialTypeRow row)
            {
                try { Database.SetMaterialTypeActive(row.Id, !row.IsActive); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
                Reload();
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.MaterialTypeRow row)
            {
                if (MessageBox.Show($"'{row.Name}' silinsin mi?", "Onay", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    try
                    {
                        if (Database.DeleteMaterialType(row.Id, out var reason))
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
