using System;
using System.Globalization;
using System.Windows;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class StockInEditDialogWindow : Window
    {
        private readonly int _id;
        public StockInEditDialogWindow(int id)
        {
            _id = id;
            InitializeComponent();
            Loaded += (_, __) => OnLoaded();
        }

        private void OnLoaded()
        {
            try
            {
                CmbProduct.ItemsSource = Database.GetActiveProducts();
                var row = Database.GetStockInById(_id);
                if (row == null) { MessageBox.Show("Kayıt bulunamadı."); DialogResult = false; Close(); return; }

                CmbProduct.SelectedValue = row.ProductId;
                TxtQty.Text = row.Quantity.ToString(CultureInfo.InvariantCulture);
                if (DateTime.TryParse(row.StockDate, out var d)) DpDate.SelectedDate = d; else DpDate.SelectedDate = DateTime.Today;
                TxtNote.Text = row.Note ?? "";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Form yüklenemedi:\n" + ex.Message);
                DialogResult = false;
                Close();
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (CmbProduct.SelectedValue == null) { MessageBox.Show("Ürün seçin."); return; }
                var raw = (TxtQty.Text ?? "").Trim().Replace(",", ".");
                if (!double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var qty) || qty <= 0)
                { MessageBox.Show("Geçerli bir miktar girin (>0)."); return; }

                var date = DpDate.SelectedDate ?? DateTime.Today;
                var note = (TxtNote.Text ?? "").Trim();
                var productId = Convert.ToInt32(CmbProduct.SelectedValue);

                Database.UpdateStockIn(_id, productId, qty, date, string.IsNullOrEmpty(note) ? null : note);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Kaydedilemedi:\n" + ex.Message);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
