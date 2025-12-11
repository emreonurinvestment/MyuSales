using System;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views.Settings
{
    public partial class ExpenseCategoriesView : UserControl
    {
        public ExpenseCategoriesView()
        {
            InitializeComponent();
            Loaded += (_, __) => Reload();
        }

        private void Reload()
        {
            grid.ItemsSource = Database.GetExpenseCategories(txtSearch.Text?.Trim(), onlyActive:false);
        }

        private void Search_Changed(object sender, TextChangedEventArgs e) => Reload();

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var name = Microsoft.VisualBasic.Interaction.InputBox("Masraf türü adı:", "Yeni Masraf Türü");
            if (!string.IsNullOrWhiteSpace(name))
            {
                try { Database.AddExpenseCategory(name); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
                Reload();
            }
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.ExpenseCategoryRow row)
            {
                var name = Microsoft.VisualBasic.Interaction.InputBox("Yeni adı girin:", "Masraf Türünü Düzenle", row.Name);
                if (!string.IsNullOrWhiteSpace(name) && name.Trim() != row.Name)
                {
                    try { Database.UpdateExpenseCategory(row.Id, name.Trim()); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    Reload();
                }
            }
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.ExpenseCategoryRow row)
            {
                try { Database.SetExpenseCategoryActive(row.Id, !row.IsActive); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
                Reload();
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Database.ExpenseCategoryRow row)
            {
                if (MessageBox.Show($"'{row.Name}' silinsin mi?", "Onay", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    try
                    {
                        if (Database.DeleteExpenseCategory(row.Id, out var reason))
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
