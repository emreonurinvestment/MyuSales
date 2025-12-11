using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Data.SQLite; // kullanım kontrolü ve silme için
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class ProductDialogWindow : Window
    {
        private Database.ProductRow _model;
        private readonly bool _isEdit;

        public ProductDialogWindow(Database.ProductRow? edit = null)
        {
            InitializeComponent();

            _isEdit = edit != null;
            _model = edit ?? new Database.ProductRow(); // IsActive varsa dokunmuyoruz

            // UI doldur
            txtName.Text = _model.Name;
            cmbUnit.SelectedIndex = _model.DefaultUnit == "sqm" ? 1 : 0;
            txtUnitPerSqm.Text = _model.DefaultUnitPerSqm?.ToString(CultureInfo.InvariantCulture) ?? "";

            // Sil butonu yalnızca edit modunda görünsün
            if (btnDelete != null)
                btnDelete.Visibility = _isEdit ? Visibility.Visible : Visibility.Collapsed;

            cmbUnit.SelectionChanged += (_, __) => UpdateVisibility();
            UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            var item = cmbUnit.SelectedItem as ComboBoxItem;
            var unit = item?.Content?.ToString();
            var isSqm = string.Equals(unit, "sqm", StringComparison.OrdinalIgnoreCase);
            if (SpUnitPerSqm != null)
                SpUnitPerSqm.Visibility = isSqm ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var name = (txtName.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show("Ürün adı zorunlu.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var unit = (cmbUnit.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "pcs";

            double? ups = null;
            if (string.Equals(unit, "sqm", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(txtUnitPerSqm.Text))
                {
                    MessageBox.Show("sqm için 1 m²/adet zorunlu.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var raw = txtUnitPerSqm.Text.Replace(" ", "").Replace(",", ".");
                if (!double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) || d <= 0)
                {
                    MessageBox.Show("1 m²/adet geçersiz.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                ups = d;
            }

            if (Database.ProductNameExists(name, _isEdit ? _model.Id : (int?)null))
            {
                MessageBox.Show("Bu ürün adı zaten var.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _model.Name = name;
            _model.DefaultUnit = unit;
            _model.DefaultUnitPerSqm = ups;

            if (_isEdit) Database.UpdateProduct(_model);
            else _model.Id = Database.AddProduct(_model);

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        // ---------------------- S İ L M E ----------------------
        private static string DbPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MyuSales.db");

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (!_isEdit)
            {
                MessageBox.Show("Yeni ürün henüz kaydedilmedi.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!File.Exists(DbPath))
            {
                MessageBox.Show("Veritabanı bulunamadı, işlem iptal.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            try
            {
                using var con = new SQLiteConnection($"Data Source={DbPath};Version=3;");
                con.Open();

                // foreign key kontrolü
                using (var fk = new SQLiteCommand("PRAGMA foreign_keys = ON;", con))
                    fk.ExecuteNonQuery();

                using var tx = con.BeginTransaction();

                int used = CountProductUsages(con, tx, _model.Id, _model.Name);
                if (used > 0)
                {
                    tx.Rollback();
                    MessageBox.Show("Bu ürün işlemlerde kullanılıyor.\nKalıcı silme YASAK. Ürün pasifleştirilecek.", "Uyarı",
                        MessageBoxButton.OK, MessageBoxImage.Warning);

                    // pasifleştir
                    using (var upd = new SQLiteCommand("UPDATE Products SET IsActive=0 WHERE Id=@id;", con, tx))
                    {
                        upd.Parameters.AddWithValue("@id", _model.Id);
                        upd.ExecuteNonQuery();
                    }
                    tx.Commit();

                    DialogResult = true;
                    Close();
                    return;
                }

                // Kullanımda değilse: yine pasifleştir (güvenli silme)
                using (var upd2 = new SQLiteCommand("UPDATE Products SET IsActive=0 WHERE Id=@id;", con, tx))
                {
                    upd2.Parameters.AddWithValue("@id", _model.Id);
                    upd2.ExecuteNonQuery();
                }

                tx.Commit();
                MessageBox.Show("Ürün PASİFLEŞTİRİLDİ. (Geri alınabilir)", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Silme sırasında hata: " + ex.Message, "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Referans tarama: gerçek tablolarınıza göre sayar; olmayan tablo/kolonlarda 0 döner.
        private static int CountProductUsages(SQLiteConnection con, SQLiteTransaction tx, int productId, string? productName)
        {
            int total = 0;

            total += TryCount(con, tx, "SELECT COUNT(1) FROM OrderItems WHERE ProductId=@id",
                              c => c.Parameters.AddWithValue("@id", productId));

            total += TryCount(con, tx, "SELECT COUNT(1) FROM Orders WHERE ProductId=@id",
                              c => c.Parameters.AddWithValue("@id", productId));

            if (!string.IsNullOrWhiteSpace(productName))
            {
                total += TryCount(con, tx, "SELECT COUNT(1) FROM Orders WHERE ProductName=@n",
                                  c => c.Parameters.AddWithValue("@n", productName!.Trim()));
            }

            // Ek: mevcut şema
            total += TryCount(con, tx, "SELECT COUNT(1) FROM Sales WHERE ProductName=@n",
                              c => c.Parameters.AddWithValue("@n", (productName ?? "").Trim()));

            total += TryCount(con, tx, "SELECT COUNT(1) FROM StockIns WHERE ProductId=@id",
                              c => c.Parameters.AddWithValue("@id", productId));

            total += TryCount(con, tx,
                "SELECT COUNT(1) FROM Deliveries d JOIN Sales s ON s.Id=d.SaleId WHERE s.ProductName=@n",
                c => c.Parameters.AddWithValue("@n", (productName ?? "").Trim()));

            return total;
        }

        private static int TryCount(SQLiteConnection con, SQLiteTransaction tx, string sql, Action<SQLiteCommand> bind)
        {
            try
            {
                using var cmd = new SQLiteCommand(sql, con, tx);
                bind(cmd);
                var obj = cmd.ExecuteScalar();
                return obj == null || obj is DBNull ? 0 : Convert.ToInt32(obj);
            }
            catch
            {
                // tablo/kolon yoksa 0 say → diğer kontroller çalışsın
                return 0;
            }
        }
        // -------------------- /S İ L M E ----------------------
    }
}
