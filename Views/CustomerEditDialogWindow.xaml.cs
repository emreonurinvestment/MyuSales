using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class CustomerEditDialogWindow : Window
    {
        private readonly bool _isEditMode;
        private readonly int? _customerId;
        private bool _formattingPhone;

        public CustomerEditDialogWindow()
        {
            InitializeComponent();
            _isEditMode = false;
            _customerId = null;
            
            // Telefon giriş kısıtları ve formatlama
            TxtPhone.PreviewTextInput += TxtPhone_PreviewTextInput;
            TxtPhone.PreviewKeyDown += TxtPhone_PreviewKeyDown;
            TxtPhone.TextChanged += TxtPhone_TextChanged;
            TxtPhone.GotFocus += TxtPhone_GotFocus;
            DataObject.AddPastingHandler(TxtPhone, TxtPhone_OnPaste);
            
            Loaded += (_, __) => { TxtName.Focus(); TxtName.SelectAll(); };
        }

        public CustomerEditDialogWindow(int customerId) : this()
        {
            _isEditMode = true;
            _customerId = customerId;
            TxtTitle.Text = "Müşteri Düzenle";
            Title = "Müşteri Düzenle";
            BtnDelete.Visibility = Visibility.Visible;
            LoadCustomerData();
        }

        private void LoadCustomerData()
        {
            if (!_customerId.HasValue) return;

            var customers = Database.GetCustomers(null);
            var customer = customers.FirstOrDefault(c => c.Id == _customerId.Value);
            
            if (customer != null)
            {
                TxtName.Text = customer.Name;
                TxtPhone.Text = Database.FormatPhoneNumber(customer.Phone ?? "");
                TxtAddress.Text = customer.Address ?? "";
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var name = (TxtName.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show("Müşteri adı zorunludur.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtName.Focus();
                return;
            }

            var phone = Database.NormalizePhoneNumber(TxtPhone.Text?.Trim());
            var address = (TxtAddress.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(address)) address = null;

            try
            {
                if (_isEditMode && _customerId.HasValue)
                {
                    Database.UpdateCustomer(_customerId.Value, name, phone, address);
                }
                else
                {
                    Database.GetOrCreateCustomerId(name, phone, address);
                }

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Müşteri kaydedilirken hata oluştu:\n{ex.Message}", "Hata", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (!_customerId.HasValue) return;

            var customers = Database.GetCustomers(null);
            var customer = customers.FirstOrDefault(c => c.Id == _customerId.Value);
            var customerName = customer?.Name ?? "Müşteri";

            var result = MessageBox.Show(
                $"'{customerName}' müşterisini silmek istediğinize emin misiniz?",
                "Müşteri Sil",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                if (Database.DeleteCustomer(_customerId.Value, out var reason))
                {
                    MessageBox.Show("Müşteri başarıyla silindi.", "Bilgi",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    DialogResult = true;
                    Close();
                }
                else
                {
                    MessageBox.Show(reason, "Silinemedi",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        // ----------------- TELEFON: SADECE RAKAM + OTOMATIK FORMATLAMA -----------------

        private void TxtPhone_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            // Sadece rakam girişine izin ver
            if (e.Text.Length == 1)
            {
                char ch = e.Text[0];
                if (char.IsDigit(ch))
                {
                    e.Handled = false;
                    return;
                }
            }
            e.Handled = true; // diğer her şey yasak
        }

        private void TxtPhone_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var tb = (System.Windows.Controls.TextBox)sender;
            var text = tb.Text ?? "";
            var digits = new string(text.Where(char.IsDigit).ToArray());
            
            // Başta 0 varsa ve kullanıcı Backspace ile silmeye çalışıyorsa
            if (e.Key == Key.Back && tb.CaretIndex <= 1 && digits.Length > 0 && digits[0] == '0')
            {
                e.Handled = true;
                return;
            }
            
            // Başta 0 varsa ve kullanıcı Delete ile silmeye çalışıyorsa
            if (e.Key == Key.Delete && tb.CaretIndex == 0 && digits.Length > 0 && digits[0] == '0')
            {
                e.Handled = true;
                return;
            }
            
            // Silme/gezinti tuşları serbest
            switch (e.Key)
            {
                case Key.Back:
                case Key.Delete:
                case Key.Left:
                case Key.Right:
                case Key.Tab:
                case Key.Home:
                case Key.End:
                    e.Handled = false; break;
                default:
                    break;
            }
        }

        private void TxtPhone_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_formattingPhone) return;
            _formattingPhone = true;

            try
            {
                var tb = (System.Windows.Controls.TextBox)sender;
                var text = tb.Text ?? "";
                
                // Sadece rakamları al
                var digits = new string(text.Where(char.IsDigit).ToArray());
                
                if (string.IsNullOrEmpty(digits))
                {
                    tb.Text = "0";
                    tb.CaretIndex = 1;
                    _formattingPhone = false;
                    return;
                }

                // Başta 0 yoksa ekle
                if (digits[0] != '0')
                {
                    digits = "0" + digits;
                }

                // 10 haneden fazla ise sınırla (0 dahil toplam 10 hane)
                if (digits.Length > 10)
                {
                    digits = digits.Substring(0, 10);
                }

                // Formatla: 0xxx xxx xxx
                string formatted;
                if (digits.Length <= 1)
                {
                    formatted = digits;
                }
                else if (digits.Length <= 4)
                {
                    formatted = digits[0] + digits.Substring(1);
                }
                else if (digits.Length <= 7)
                {
                    formatted = $"{digits[0]}{digits.Substring(1, 3)} {digits.Substring(4)}";
                }
                else
                {
                    formatted = $"{digits[0]}{digits.Substring(1, 3)} {digits.Substring(4, 3)} {digits.Substring(7)}";
                }

                // Caret pozisyonunu koru
                var caretPos = tb.CaretIndex;
                var oldText = tb.Text ?? "";
                tb.Text = formatted;
                
                // Caret pozisyonunu ayarla (formatlama sonrası)
                if (caretPos <= oldText.Length)
                {
                    // Formatlanmış metindeki karşılık gelen pozisyonu bul
                    var digitCount = 0;
                    var newCaretPos = 0;
                    for (int i = 0; i < oldText.Length && i < caretPos; i++)
                    {
                        if (char.IsDigit(oldText[i]))
                        {
                            digitCount++;
                            // Formatlanmış metinde bu rakamın pozisyonunu bul
                            if (digitCount <= 1)
                                newCaretPos = 1;
                            else if (digitCount <= 4)
                                newCaretPos = digitCount;
                            else if (digitCount <= 7)
                                newCaretPos = digitCount + 1; // Boşluk için +1
                            else
                                newCaretPos = digitCount + 2; // İki boşluk için +2
                        }
                    }
                    tb.CaretIndex = Math.Min(newCaretPos, formatted.Length);
                }
            }
            finally
            {
                _formattingPhone = false;
            }
        }

        private void TxtPhone_OnPaste(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.Text)) { e.CancelCommand(); return; }

            var pasted = (e.DataObject.GetData(DataFormats.Text) as string ?? "").Trim();
            
            // Sadece rakamları al
            var digits = new string(pasted.Where(char.IsDigit).ToArray());
            
            if (string.IsNullOrEmpty(digits))
            {
                e.CancelCommand();
                return;
            }

            // 10 haneden fazla ise sınırla (0 dahil toplam 10 hane)
            if (digits.Length > 10)
            {
                digits = digits.Substring(0, 10);
            }

            // Yapıştırma işlemini iptal et ve manuel olarak ekle
            e.CancelCommand();
            var tb = (System.Windows.Controls.TextBox)sender;
            var before = tb.Text.Substring(0, tb.SelectionStart);
            var after = tb.Text.Substring(tb.SelectionStart + tb.SelectionLength);
            var allDigits = new string((before + digits + after).Where(char.IsDigit).ToArray());
            
            if (allDigits.Length > 10)
            {
                allDigits = allDigits.Substring(0, 10);
            }

            // Başta 0 yoksa ekle
            if (allDigits.Length > 0 && allDigits[0] != '0')
            {
                allDigits = "0" + allDigits;
                if (allDigits.Length > 10)
                {
                    allDigits = allDigits.Substring(0, 10);
                }
            }
            else if (allDigits.Length == 0)
            {
                allDigits = "0";
            }

            // Formatla ve ata
            var formatted = Database.FormatPhoneNumber(allDigits);
            tb.Text = formatted;
            tb.CaretIndex = formatted.Length;
        }

        private void TxtPhone_GotFocus(object sender, RoutedEventArgs e)
        {
            var tb = (System.Windows.Controls.TextBox)sender;
            var text = tb.Text ?? "";
            var digits = new string(text.Where(char.IsDigit).ToArray());
            
            // Eğer boşsa veya 0 ile başlamıyorsa 0 ekle
            if (string.IsNullOrEmpty(digits) || (digits.Length > 0 && digits[0] != '0'))
            {
                if (string.IsNullOrEmpty(digits))
                {
                    tb.Text = "0";
                    tb.CaretIndex = 1;
                }
                else
                {
                    digits = "0" + digits;
                    if (digits.Length > 10)
                    {
                        digits = digits.Substring(0, 10);
                    }
                    var formatted = Database.FormatPhoneNumber(digits);
                    tb.Text = formatted;
                    tb.CaretIndex = formatted.Length;
                }
            }
        }
    }
}
