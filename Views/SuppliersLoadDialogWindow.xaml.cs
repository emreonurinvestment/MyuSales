using System;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Data.SQLite;
using MyuSales.Data;

#nullable disable
namespace MyuSales.Views
{
    public partial class SuppliersLoadDialogWindow : Window
    {
        private int? _editingId = null;

        public SuppliersLoadDialogWindow()
        {
            InitializeComponent();
            Loaded += (_, __) => Init();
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

        private void Init()
        {
            try
            {
                DpDate.SelectedDate = DateTime.Today;
                TxtTime.Text = DateTime.Now.ToString("HH:mm");
                CboSupplier.ItemsSource = Database.GetSuppliers(null);
                CboMaterial.ItemsSource = Database.GetMaterialTypes(null, true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (DpDate.SelectedDate == null) { MessageBox.Show("Tarih seç."); return; }
                if (string.IsNullOrWhiteSpace(TxtTime.Text)) { MessageBox.Show("Saat gir."); return; }
                if (CboSupplier.SelectedValue == null) { MessageBox.Show("Tedarikçi seç."); return; }
                if (CboMaterial.SelectedValue == null) { MessageBox.Show("Materyal türü seç."); return; }
                if (!double.TryParse(TxtTon.Text.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var tons) || tons <= 0)
                {
                    MessageBox.Show("Ton sayısal ve > 0 olmalı."); return;
                }

                var dt = DateTime.ParseExact(
                    (DpDate.SelectedDate ?? DateTime.Today).ToString("yyyy-MM-dd") + " " + TxtTime.Text.Trim(),
                    "yyyy-MM-dd HH:mm",
                    CultureInfo.InvariantCulture
                );

                if (_editingId.HasValue)
                {
                    using var con = OpenViaReflection();
                    EnsureSupplierLoadsViaReflection(con);
                    using var cmd = new SQLiteCommand("UPDATE SupplierLoads SET At=@at, SupplierId=@sid, MaterialTypeId=@mid, Tons=@t, Note=@n WHERE Id=@id;", con);
                    cmd.Parameters.AddWithValue("@id", _editingId.Value);
                    cmd.Parameters.AddWithValue("@at", dt.ToString("yyyy-MM-dd HH:mm:ss"));
                    cmd.Parameters.AddWithValue("@sid", Convert.ToInt32(CboSupplier.SelectedValue));
                    cmd.Parameters.AddWithValue("@mid", Convert.ToInt32(CboMaterial.SelectedValue));
                    cmd.Parameters.AddWithValue("@t", tons);
                    cmd.Parameters.AddWithValue("@n", TxtNote.Text?.Trim() ?? "");
                    if (cmd.ExecuteNonQuery() == 0) { MessageBox.Show("Güncellenecek kayıt bulunamadı."); return; }
                }
                else
                {
                    Database.AddSupplierLoad(
                        dt,
                        Convert.ToInt32(CboSupplier.SelectedValue),
                        Convert.ToInt32(CboMaterial.SelectedValue),
                        tons,
                        TxtNote.Text?.Trim() ?? ""
                    );
                }

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        public void SetInitial(int id, DateTime at, string supplierName, string materialName, double tons, string note)
        {
            _editingId = id;
            DpDate.SelectedDate = at.Date;
            TxtTime.Text = at.ToString("HH:mm");
            if (CboSupplier.ItemsSource == null) CboSupplier.ItemsSource = Database.GetSuppliers(null);
            if (CboMaterial.ItemsSource == null) CboMaterial.ItemsSource = Database.GetMaterialTypes(null, true);

            foreach (var item in CboSupplier.Items)
            {
                dynamic it = item;
                if (string.Equals((string)it.Name, supplierName, StringComparison.OrdinalIgnoreCase)) { CboSupplier.SelectedItem = item; break; }
            }
            foreach (var item in CboMaterial.Items)
            {
                dynamic it = item;
                if (string.Equals((string)it.Name, materialName, StringComparison.OrdinalIgnoreCase)) { CboMaterial.SelectedItem = item; break; }
            }

            TxtTon.Text = tons.ToString(CultureInfo.InvariantCulture);
            TxtNote.Text = note ?? "";
            Title = "Tedarikçi Girişi - Düzenle";
        }
    }
}