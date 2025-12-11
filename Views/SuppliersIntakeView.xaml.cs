using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Data.SQLite;
using MyuSales.Data;

#nullable disable
namespace MyuSales.Views
{
    public partial class SuppliersIntakeView : UserControl
    {
        public SuppliersIntakeView()
        {
            InitializeComponent();
            Loaded += (_, __) => { SetToday(); Reload(); };
        }

        private static SQLiteConnection OpenViaReflection()
        {
            var m = typeof(Database).GetMethod("Open", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (m == null) throw new InvalidOperationException("Database.Open() bulunamadı.");
            return (SQLiteConnection)m.Invoke(null, null);
        }
        private static void EnsureSupplierLoadsViaReflection(SQLiteConnection con)
        {
            var m = typeof(Database).GetMethod("EnsureSupplierLoads", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(SQLiteConnection) }, null);
            m?.Invoke(null, new object[] { con });
        }

        private void SetToday()
        {
            var t = DateTime.Today;
            DpFrom.SelectedDate = t;
            DpTo.SelectedDate = t;
        }

        private void Today_Click(object sender, RoutedEventArgs e) { SetToday(); Reload(); }
        private void Filter_Click(object sender, RoutedEventArgs e) { Reload(); }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var win = new SuppliersLoadDialogWindow() { Owner = Window.GetWindow(this) };
            if (win.ShowDialog() == true) Reload();
        }

        private void Reload()
        {
            var from = DpFrom.SelectedDate ?? DateTime.Today;
            var to = (DpTo.SelectedDate ?? DateTime.Today).Date.AddDays(1).AddSeconds(-1);
            GridLoads.ItemsSource = Database.GetSupplierLoads(from, to);
        }

        private void EditRow_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is SupplierLoadRow row)
            {
                var win = new SuppliersLoadDialogWindow() { Owner = Window.GetWindow(this) };
                win.SetInitial(row.Id, row.At, row.SupplierName, row.MaterialName, row.Tons, row.Note);
                if (win.ShowDialog() == true) Reload();
            }
        }

        private void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is SupplierLoadRow row)
            {
                if (MessageBox.Show(
                        $"Kaydı silmek istiyor musun?\n#{row.Id} - {row.SupplierName}, {row.MaterialName}",
                        "Silme Onayı", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                try
                {
                    using var con = OpenViaReflection();
                    EnsureSupplierLoadsViaReflection(con);
                    using var cmd = new SQLiteCommand("DELETE FROM SupplierLoads WHERE Id=@id;", con);
                    cmd.Parameters.AddWithValue("@id", row.Id);
                    cmd.ExecuteNonQuery();
                    Reload();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                }
            }
        }
    }
}