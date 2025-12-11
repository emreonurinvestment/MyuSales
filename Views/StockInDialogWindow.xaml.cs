using System;
using System.Globalization;
using System.Windows;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class StockInDialogWindow : Window
    {
        public StockInDialogWindow()
        {
            InitializeComponent();
            Loaded += (_, __) => OnLoaded();
        }

        private void OnLoaded()
        {
            try
            {
                CmbProduct.ItemsSource = Database.GetActiveProducts();
                if (CmbProduct.Items.Count > 0) CmbProduct.SelectedIndex = 0;
                DpDate.SelectedDate = DateTime.Today;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ürünler yüklenemedi: " + ex.Message);
                DialogResult = false;
                Close();
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (CmbProduct.SelectedValue == null)
                {
                    MessageBox.Show("Ürün seçin."); return;
                }
                var raw = (TxtQty.Text ?? "").Trim().Replace(",", ".");
                if (!double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var qty) || qty <= 0)
                {
                    MessageBox.Show("Geçerli bir miktar girin (>0)."); return;
                }
                var date = DpDate.SelectedDate ?? DateTime.Today;
                var note = (TxtNote.Text ?? "").Trim();
                var productId = Convert.ToInt32(CmbProduct.SelectedValue);

                Database.AddStockIn(productId, qty, date, string.IsNullOrEmpty(note) ? null : note);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Stok girişi yapılamadı:\n" + ex.Message);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
