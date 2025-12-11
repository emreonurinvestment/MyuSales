using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class ExpenseDialogWindow : Window
    {
        private readonly int _editId;

        public ExpenseDialogWindow()
        {
            InitializeComponent();
            _editId = 0;
            Loaded += (_, __) => OnLoaded();
        }

        public ExpenseDialogWindow(int editId) : this()
        {
            _editId = editId;
        }

        private void OnLoaded()
        {
            try
            {
                CmbMethod.ItemsSource = Database.CashMethods.ToList();
                CmbMethod.SelectedItem = "cash";

                DpDate.SelectedDate = DateTime.Today;

                if (_editId > 0)
                {
                    var rows = Database.GetExpenses("1900-01-01", "2999-12-31", null, null);
                    var row = rows.Find(x => x.Id == _editId);
                    if (row == null) { MessageBox.Show("Kayıt bulunamadı."); DialogResult = false; Close(); return; }

                    if (DateTime.TryParse(row.ExpenseDate, out var d)) DpDate.SelectedDate = d;
                    CmbMethod.SelectedItem = row.Method;
                    TxtAmount.Text = row.Amount.ToString(CultureInfo.InvariantCulture);
                    TxtDesc.Text = row.Description ?? "";
                }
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
                var date = DpDate.SelectedDate ?? DateTime.Today;
                var method = (CmbMethod.SelectedItem?.ToString() ?? "cash").ToLowerInvariant();

                var raw = (TxtAmount.Text ?? "").Trim().Replace(",", ".");
                if (!double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                { MessageBox.Show("Geçerli bir tutar girin (>0)."); return; }

                var obj = new Database.ExpenseRow
                {
                    Id = _editId,
                    ExpenseDate = date.ToString("yyyy-MM-dd"),
                    Method = method,
                    Amount = amount,
                    Category = null,
                    Description = (TxtDesc.Text ?? "").Trim()
                };

                if (_editId == 0) Database.AddExpense(obj); else Database.UpdateExpense(obj);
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
