using System.Windows;

namespace MyuSales.Views
{
    public partial class SupplierAddDialogWindow : Window
    {
        public string SupplierName { get; private set; } = "";

        public SupplierAddDialogWindow()
        {
            InitializeComponent();
            Loaded += (_, __) => { TxtName.Focus(); TxtName.SelectAll(); };
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var n = (TxtName.Text ?? "").Trim();
            if (n.Length == 0) { MessageBox.Show("Ad girin."); return; }
            SupplierName = n;
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
